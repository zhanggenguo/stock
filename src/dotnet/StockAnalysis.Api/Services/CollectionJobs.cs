using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Dapper;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;
using StockAnalysis.Collection;

namespace StockAnalysis.Api.Services;

public sealed record CollectionRequest(string? Type, DateOnly? StartDate, DateOnly? EndDate,
    double? IntervalSeconds, string? Source = null);
public sealed record CollectionDebugRequest(bool Enabled);

public sealed class CollectionJob
{
    public long Id { get; set; }
    public string Type { get; set; } = "";
    public string Source { get; set; } = "official";
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string DateRange => StartDate.HasValue && EndDate.HasValue
        ? $"{StartDate.Value:yyyy-MM-dd} 至 {EndDate.Value:yyyy-MM-dd}" : "";
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string Stage { get; set; } = "queued";
    public string Status { get; set; } = "running";
    public int? Collected { get; set; }
    public int? CollectionFailed { get; set; }
    public int? Written { get; set; }
    public int? ImportFailed { get; set; }
    public int? ProgressDone { get; set; }
    public int? ProgressTotal { get; set; }
    public double? IntervalSeconds { get; set; }
    public int? ProgressPercent => ProgressTotal.GetValueOrDefault() > 0 && ProgressDone.HasValue
        ? (int)Math.Min(100, ProgressDone.Value * 100 / ProgressTotal.GetValueOrDefault())
        : null;
    public string? Message { get; set; }
}

public sealed class CollectionJobs(
    Db db, MigrationRunner migrations, CompanyImporter companies, MarketImport market,
    IndustryQuery industries, FundImport funds, FundHoldingImport fundHoldings,
    TurnoverImport turnovers, MarketCapImport capTotals, MarketTotalsCollector marketTotals,
    IConfiguration config, ILogger<CollectionJobs> logger) : BackgroundService
{
    private readonly object _debugLock = new();
    private readonly Queue<string> _debugLines = new();
    private bool _debugEnabled;
    private const int MaxDebugLines = 500;

    public object GetDebugLog()
    {
        lock (_debugLock)
            return new { enabled = _debugEnabled, lines = _debugLines.ToArray() };
    }

    public void SetDebugEnabled(bool enabled)
    {
        lock (_debugLock)
        {
            _debugEnabled = enabled;
            if (!enabled) _debugLines.Clear();
        }
        DebugLog(enabled ? "调试日志已开启" : "调试日志已关闭");
    }

    private void DebugLog(string message)
    {
        lock (_debugLock)
        {
            if (!_debugEnabled) return;
            var line = $"[{DateTime.Now:HH:mm:ss.fff}] {message}";
            _debugLines.Enqueue(line);
            while (_debugLines.Count > MaxDebugLines) _debugLines.Dequeue();
            logger.LogInformation("采集调试 {Line}", line);
        }
    }
    private static readonly Regex ProgressPattern = new(
        @"(?:__PROGRESS__|已处理)\s+(\d+)\s*/\s*(\d+)", RegexOptions.Compiled);

    private readonly SemaphoreSlim _gate = new(1);
    private readonly Channel<CollectionJob> _queue = Channel.CreateUnbounded<CollectionJob>();
    private bool _initialized;
    private long? _active;

    private async Task InitializeAsync()
    {
        if (_initialized) return;
        var report = await migrations.MigrateAsync();
        if (report.HasError)
            throw new InvalidOperationException("采集管理数据库迁移失败，请查看服务日志。");

        await using var conn = db.Open();
        await conn.ExecuteAsync("""
            UPDATE collection_job SET status = 'interrupted', ended_at = CURRENT_TIMESTAMP(6),
              message = '服务重启，任务未完成；可重新发起采集。'
            WHERE status = 'running'
            """);
        _initialized = true;
    }

    public async Task<CollectionJob?> QueueAsync(CollectionRequest request)
    {
        DebugLog($"收到采集请求，类型 {request.Type}，日期 {request.StartDate} 至 {request.EndDate}");
        await _gate.WaitAsync();
        try
        {
            await InitializeAsync();
            if (_active.HasValue) return null;

            var job = new CollectionJob
            {
                Type = request.Type!,
                Source = request.Source ?? "official",
                StartDate = request.StartDate?.ToDateTime(TimeOnly.MinValue),
                EndDate = request.EndDate?.ToDateTime(TimeOnly.MinValue),
                StartedAt = DateTime.Now,
                IntervalSeconds = Math.Max(request.IntervalSeconds ?? 0.5, 0.5)
            };
            await using var conn = db.Open();
            job.Id = await conn.ExecuteScalarAsync<long>("""
                INSERT INTO collection_job (job_type, start_date, end_date, started_at, stage, status, throttle_seconds)
                VALUES (@Type, @StartDate, @EndDate, @StartedAt, @Stage, @Status, @IntervalSeconds);
                SELECT LAST_INSERT_ID();
                """, job);
            _active = job.Id;
            await _queue.Writer.WriteAsync(job);
            DebugLog($"任务 {job.Id} 已入队");
            return job;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<CollectionJob>> ListAsync(string type)
    {
        await _gate.WaitAsync();
        try
        {
            await InitializeAsync();
        }
        finally
        {
            _gate.Release();
        }

        await using var conn = db.Open();
        return (await conn.QueryAsync<CollectionJob>("""
            SELECT id AS Id, job_type AS Type, start_date AS StartDate, end_date AS EndDate,
              started_at AS StartedAt, ended_at AS EndedAt,
              stage AS Stage, status AS Status, collected AS Collected, collection_failed AS CollectionFailed,
              written AS Written, import_failed AS ImportFailed,
              progress_done AS ProgressDone, progress_total AS ProgressTotal,
              throttle_seconds AS IntervalSeconds, message AS Message
            FROM collection_job WHERE job_type = @type ORDER BY id DESC LIMIT 100
            """, new { type })).AsList();
    }

    public async Task<IReadOnlyList<StockAnalysis.Api.Models.FetchLog>> CompanyRunsAsync()
    {
        await using var conn = db.Open();
        return (await conn.QueryAsync<StockAnalysis.Api.Models.FetchLog>("""
            SELECT task AS Task, source AS Source, fetched_at AS FetchedAt, total AS Total, ok AS Ok,
              fail AS Fail, note AS Note
            FROM fetch_log WHERE task = 'company_info'
            ORDER BY fetched_at DESC, id DESC LIMIT 100
            """)).AsList();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _gate.WaitAsync(stoppingToken);
        try
        {
            await InitializeAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "采集管理初始化失败，将在首次请求时重试");
        }
        finally
        {
            _gate.Release();
        }

        await foreach (var job in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            DebugLog($"任务 {job.Id} 开始执行");
            try
            {
                await RunAsync(job, stoppingToken);
                job.Stage = "complete";
                job.Status = job.CollectionFailed > 0 || job.ImportFailed > 0 ? "partial" : "success";
                job.Message = job.Status == "partial"
                    ? (string.IsNullOrEmpty(job.Message) ? "有效数据已入库，部分记录处理失败。" : job.Message)
                    : "采集及入库完成。";
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                job.Status = "interrupted";
                job.Message = "服务停止，任务未完成。";
            }
            catch (Exception ex)
            {
                DebugLog($"任务 {job.Id} 在 {job.Stage} 失败：{ex.Message}");
                logger.LogError(ex, "采集任务 {JobId} 在 {Stage} 失败", job.Id, job.Stage);
                job.Status = "failed";
                job.Message = ex.Message;
            }
            finally
            {
                job.EndedAt = DateTime.Now;
                DebugLog($"任务 {job.Id} 结束：{job.Status}，采集成功 {job.Collected}，失败 {job.CollectionFailed}，入库 {job.Written}，入库错误 {job.ImportFailed}");
                try
                {
                    await SaveAsync(job);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "无法保存采集任务 {JobId} 的结果", job.Id);
                }

                await _gate.WaitAsync();
                _active = null;
                _gate.Release();
            }
        }
    }

    private async Task RunAsync(CollectionJob job, CancellationToken ct)
    {
        var root = config["Collection:ProjectRoot"];
        if (string.IsNullOrWhiteSpace(root))
            root = FindProjectRoot();
        if ((root is null || !Directory.Exists(root)) && job.Type is "turnover" or "marketcap")
            root = AppContext.BaseDirectory;
        if (root is null || !Directory.Exists(root))
            throw new InvalidOperationException("找不到采集项目目录，请设置 Collection:ProjectRoot。");

        root = Path.GetFullPath(root);
        var raw = Path.Combine(root, "data", "collection-jobs", $"{job.Id}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(raw);
        DebugLog($"任务 {job.Id} 已创建采集批次目录");
        var companyScript = Path.Combine(root, "src", "phase1", "fetch_company.py");
        var isFund = job.Type == "fund";
        var isTurnover = job.Type == "turnover";
        var isMarketCap = job.Type == "marketcap";
        DebugLog($"任务 {job.Id} 准备执行 {job.Type} 采集");
        if (job.Type == "market")
        {
            await SetStageAsync(job, "security_list");
            await RunPythonAsync(root, raw, companyScript,
                ["--list-only", "--throttle", Math.Max(job.IntervalSeconds ?? 0.5, 0.5).ToString("0.###", CultureInfo.InvariantCulture)], ct, job: job);
        }
        else if (isFund)
        {
            DebugLog($"任务 {job.Id} 开始导出已有基金持仓代码");
            // 采集脚本不读库，这里导出「有 A 股持仓的基金代码」，让档案/净值采集优先覆盖这些基金。
            await ExportFundCodesAsync(raw, ct);
        }

        if (isTurnover && job.StartDate is null && job.EndDate is null)
        {
            DebugLog($"任务 {job.Id} 查询已有行情的日期范围");
            // 成交额补采默认覆盖库内已有行情的全部交易日，避免把采集范围写死在脚本里。
            await using var conn = db.Open();
            var range = await conn.QuerySingleAsync<(DateTime Min, DateTime Max)>("""
                SELECT COALESCE(MIN(trade_date), CURDATE()), COALESCE(MAX(trade_date), CURDATE())
                FROM fact_market_cap_daily
                """);
            job.StartDate = range.Min;
            job.EndDate = range.Max;
            DebugLog($"任务 {job.Id} 补采范围 {range.Min:yyyy-MM-dd} 至 {range.Max:yyyy-MM-dd}");
        }

        if (isMarketCap && (job.StartDate is null || job.EndDate is null))
        {
            job.StartDate = new DateTime(2020, 1, 1);
            job.EndDate = DateTime.Today;
            DebugLog($"任务 {job.Id} 默认补采范围 {job.StartDate:yyyy-MM-dd} 至 {job.EndDate:yyyy-MM-dd}");
        }

        if (isTurnover || isMarketCap)
        {
            await CollectMarketTotalsAsync(job, raw, ct, isMarketCap);
            return;
        }

        await SetStageAsync(job, "collecting");
        var isCompany = job.Type == "company";
        var interval = Math.Max(job.IntervalSeconds ?? 0.5, 0.5);
        job.IntervalSeconds = interval;
        var throttle = interval.ToString("0.###", CultureInfo.InvariantCulture);
        DebugLog($"任务 {job.Id} 请求间隔 {throttle} 秒，开始采集原始文件");
        if (isCompany)
            await RunPythonAsync(root, raw, companyScript, ["--workers", "8", "--throttle", throttle], ct, job: job);
        else if (isFund)
            await RunPythonAsync(root, raw, Path.Combine(root, "src", "phase3", "fetch_fund.py"),
                ["--workers", "8", "--throttle", throttle], ct, allowPartial: true, job: job);
        else
            await RunPythonAsync(root, raw, Path.Combine(root, "src", "phase2", "fetch_market.py"),
                ["--start-date", job.StartDate!.Value.ToString("yyyy-MM-dd"),
                 "--end-date", job.EndDate!.Value.ToString("yyyy-MM-dd"),
                 "--throttle", throttle], ct, allowPartial: true, job: job);

        var importDirectory = Path.Combine(raw, isCompany ? "companies" : isFund ? "funds" : "market");
        var logPath = Path.Combine(isCompany ? raw : importDirectory, "fetch_log.json");
        using (var log = JsonDocument.Parse(await File.ReadAllTextAsync(logPath, ct)))
        {
            job.Collected = log.RootElement.GetProperty("ok").GetInt32();
            job.CollectionFailed = log.RootElement.GetProperty("fail").GetInt32();
            if (log.RootElement.TryGetProperty("total", out var total) && total.ValueKind == JsonValueKind.Number)
                job.ProgressTotal = total.GetInt32();
            if (log.RootElement.TryGetProperty("aborted", out var aborted) && aborted.ValueKind == JsonValueKind.True)
            {
                var reason = log.RootElement.TryGetProperty("abort_reason", out var cause) ? cause.GetString() : null;
                job.Message = "采集提前终止，已保存有效数据。原因：" + (reason ?? "数据源不可用");
            }
        }
        job.ProgressDone = Math.Min(job.ProgressTotal ?? int.MaxValue,
            job.Collected.GetValueOrDefault() + job.CollectionFailed.GetValueOrDefault());
        DebugLog($"任务 {job.Id} 采集文件读取完成，成功 {job.Collected}，失败 {job.CollectionFailed}");
        job.Written = 0;
        if (job.Collected == 0)
            throw new InvalidOperationException(job.Message ?? "本次采集没有取得有效数据。");

        await SetStageAsync(job, "importing");
        DebugLog($"任务 {job.Id} 开始解析原始文件并导入数据库");
        if (isCompany)
        {
            var result = await companies.ImportAsync(importDirectory, ct);
            job.Written = result.Imported;
            job.ImportFailed = result.Errors.Count;
            if (job.Written == 0)
                throw new InvalidOperationException("没有公司资料成功入库。");

            await SetStageAsync(job, "rebuilding");
            DebugLog($"任务 {job.Id} 公司数据已入库，开始重建行业映射");
            await industries.RebuildAsync("EM");
            DebugLog($"任务 {job.Id} 行业映射重建完成");
        }
        else if (isFund)
        {
            var result = await funds.ImportAsync(importDirectory, ct);
            DebugLog($"任务 {job.Id} 基金主档及净值已导入，开始规范化基金持仓");
            // 采集完基金主档后同步一次 jjcg 规范化，保证 fund_holding 始终与库内股东数据一致。
            var holdings = await fundHoldings.ImportAsync(ct);
            job.Written = result.FundRows + (int)result.NavRows + (int)holdings.Rows;
            job.ImportFailed = result.Failed + holdings.Failed;
            if (result.FundRows == 0 && result.NavRows == 0)
                throw new InvalidOperationException("没有基金数据成功入库。");
        }
        else
        {
            var result = await market.ImportAsync(importDirectory, ct: ct);
            job.Written = result.Written;
            job.ImportFailed = result.Errors.Count;
            if (result.WriteFailed)
                throw new InvalidOperationException("行情入库失败，已提交的批次保留，可重新采集。");
            if (job.Written == 0)
                throw new InvalidOperationException("没有行情记录成功入库。");
        }
    }

    private async Task CollectMarketTotalsAsync(CollectionJob job, string raw, CancellationToken ct, bool isMarketCap = false)
    {
        await SetStageAsync(job, "collecting");
        var lastSave = Stopwatch.StartNew();
        var effectiveInterval = Math.Max(job.IntervalSeconds ?? 0.5, 0.5);
        DebugLog($"任务 {job.Id} 交易所汇总采集间隔 {effectiveInterval:0.##} 秒，类型 {job.Type}");
        var result = await marketTotals.CollectAsync(DateOnly.FromDateTime(job.StartDate!.Value),
            DateOnly.FromDateTime(job.EndDate!.Value), TimeSpan.FromSeconds(effectiveInterval),
            async (progress, token) =>
            {
                job.ProgressDone = progress.Done;
                job.ProgressTotal = progress.Total;
                job.Collected = progress.Succeeded;
                job.CollectionFailed = progress.Failed;
                DebugLog($"任务 {job.Id} {progress.Message}（{progress.Done}/{progress.Total}）");
                if (lastSave.Elapsed >= TimeSpan.FromSeconds(2) || progress.Done == progress.Total)
                {
                    token.ThrowIfCancellationRequested();
                    await SaveAsync(job);
                    lastSave.Restart();
                }
            }, ct, message => DebugLog($"任务 {job.Id} {message}"), job.Source);
        var directory = Path.Combine(raw, "turnover");
        Directory.CreateDirectory(directory);
        var items = result.Items.Select(x => new Dictionary<string, string>
        {
            ["trade_date"] = x.TradeDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["source"] = x.Source,
            ["SSE"] = x.SseAmount.ToString(CultureInfo.InvariantCulture),
            ["SZSE"] = x.SzseAmount.ToString(CultureInfo.InvariantCulture)
        });
        await File.WriteAllTextAsync(Path.Combine(directory, "market_totals.json"),
            JsonSerializer.Serialize(new { items }), ct);

        var capItems = new List<object>();
        foreach (var x in result.Items)
        {
            if (x.SseTotalCap is null or <= 0 || x.SzseTotalCap is null or <= 0)
            {
                result.Failures.Add($"{x.TradeDate:yyyy-MM-dd} 官方总市值字段缺失");
                continue;
            }
            static string? Num(decimal? v) => v?.ToString(CultureInfo.InvariantCulture);
            capItems.Add(new Dictionary<string, object>
            {
                ["trade_date"] = x.TradeDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["source"] = x.Source,
                ["SSE"] = new Dictionary<string, string?>
                {
                    ["total_cap"] = Num(x.SseTotalCap), ["float_cap"] = Num(x.SseFloatCap),
                    ["listed_count"] = x.SseListed?.ToString(CultureInfo.InvariantCulture),
                    ["avg_pe"] = Num(x.SseAvgPe)
                },
                ["SZSE"] = new Dictionary<string, string?>
                {
                    ["total_cap"] = Num(x.SzseTotalCap), ["float_cap"] = Num(x.SzseFloatCap),
                    ["listed_count"] = x.SzseListed?.ToString(CultureInfo.InvariantCulture)
                }
            });
        }
        await File.WriteAllTextAsync(Path.Combine(directory, "market_cap_official.json"),
            JsonSerializer.Serialize(new { items = capItems }), ct);
        await File.WriteAllTextAsync(Path.Combine(directory, "fetch_log.json"),
            JsonSerializer.Serialize(new { total = result.Total, ok = result.Items.Count,
                processed = result.Processed, aborted = result.Aborted,
                fail = result.Failures.Count, failures = result.Failures }), ct);
        if (result.Items.Count == 0)
            throw new InvalidOperationException(result.Failures.Count > 0
                ? (result.Aborted ? "数据源限流或不可用，已停止剩余日期。" : "本次采集没有取得有效数据：") + string.Join("；", result.Failures.Take(3))
                : "所选日期没有可用交易所数据，可能休市或尚未发布。");
        if (result.Failures.Count > 0)
            job.Message = (result.Aborted ? "数据源限流或不可用，已停止剩余日期；" : "") +
                "部分日期采集失败：" + string.Join("；", result.Failures.Take(3));
        await SetStageAsync(job, "importing");
        if (isMarketCap)
        {
            if (capItems.Count == 0)
                throw new InvalidOperationException("本次采集没有取得有效官方总市值数据：" +
                    string.Join("；", result.Failures.Take(3)));
            var imported = await capTotals.ImportOfficialAsync(directory, ct);
            job.Written = imported.Written;
            job.ImportFailed = imported.Errors.Count;
            if (imported.WriteFailed || imported.Written == 0)
                throw new InvalidOperationException("官方总市值入库失败。");
            // 市值采集也取得成交额，需将同批汇总导入成交额表。
            TurnoverImportResult relatedTurnover;
            try
            {
                relatedTurnover = await turnovers.ImportMarketTotalsAsync(directory, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new InvalidOperationException("总市值已入库，关联成交额入库失败。", ex);
            }
            job.ImportFailed += relatedTurnover.Errors.Count;
            if (relatedTurnover.WriteFailed || relatedTurnover.Written == 0)
                throw new InvalidOperationException("总市值已入库，关联成交额入库失败。");
            DebugLog($"任务 {job.Id} 关联成交额入库 {relatedTurnover.Written} 条");
            return;
        }
        var turnoverImported = await turnovers.ImportMarketTotalsAsync(directory, ct);
        job.Written = turnoverImported.Written;
        job.ImportFailed = turnoverImported.Errors.Count;
        if (turnoverImported.WriteFailed || turnoverImported.Written == 0)
            throw new InvalidOperationException("成交额汇总入库失败。");
    }

    private async Task ExportFundCodesAsync(string raw, CancellationToken ct)
    {
        await using var conn = db.Open();
        // 按可见持仓市值倒序：优先给重仓 A 股的基金（含场内 ETF）补档案与净值，
        // 这些基金往往不在东财开放式基金排行清单里，只有档案接口能补全类型/规模/经理。
        var codes = (await conn.QueryAsync<string>(new CommandDefinition(
            "SELECT fund_code FROM fund_holding GROUP BY fund_code ORDER BY SUM(hold_value) DESC",
            cancellationToken: ct))).ToList();
        if (codes.Count == 0)
            codes = (await conn.QueryAsync<string>(new CommandDefinition(
                "SELECT fund_code FROM fund ORDER BY fund_code", cancellationToken: ct))).ToList();
        await File.WriteAllTextAsync(Path.Combine(raw, "fund_codes.json"),
            JsonSerializer.Serialize(new { codes }), ct);
        logger.LogInformation("基金采集导出持仓基金代码 {Count} 只", codes.Count);
    }

    private static string? FindProjectRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "src", "phase1", "fetch_company.py")))
                    return dir.FullName;
            }
        }
        return null;
    }

    private string ResolvePythonExecutable()
    {
        var configured = config["Collection:PythonExecutable"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (configured.Contains('/') || configured.Contains('\\'))
            {
                var fullPath = Path.GetFullPath(configured);
                if (!File.Exists(fullPath))
                    throw new FileNotFoundException(
                        $"配置的 Python 解释器不存在：{fullPath}。请修改 appsettings.json 的 Collection:PythonExecutable，或设置环境变量 Collection__PythonExecutable。",
                        fullPath);
                return fullPath;
            }

            // 允许配置 "python"/"python3" 这类命令名，交由操作系统解析 PATH。
            return configured;
        }

        var fromPath = FindExecutableOnPath("python") ?? FindExecutableOnPath("python3");
        if (fromPath is not null) return fromPath;

        var bundled = FindWorkBuddyPython();
        if (bundled is not null) return bundled;

        throw new FileNotFoundException(
            "找不到可用的 Python 解释器。请安装 Python 3 并加入 PATH，或设置环境变量 Collection__PythonExecutable 指向 python.exe。");
    }

    private static string? FindExecutableOnPath(string name)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path)) return null;

        var fileName = OperatingSystem.IsWindows() ? name + ".exe" : name;
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate;
            try
            {
                candidate = Path.Combine(directory.Trim('"'), fileName);
            }
            catch (ArgumentException)
            {
                continue;
            }

            // WindowsApps 下的应用别名是 0 字节占位文件，启动只会跳转商店，不能当解释器用。
            if (File.Exists(candidate) && new FileInfo(candidate).Length > 0)
                return candidate;
        }
        return null;
    }

    private static string? FindWorkBuddyPython()
    {
        var versions = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".workbuddy", "binaries", "python", "versions");
        if (!Directory.Exists(versions)) return null;

        return Directory.EnumerateDirectories(versions)
            .Select(directory => Path.Combine(directory, "python.exe"))
            .Where(File.Exists)
            .OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private async Task RunPythonAsync(string root, string raw, string script, string[] args,
        CancellationToken ct, bool allowPartial = false, CollectionJob? job = null)
    {
        if (!File.Exists(script))
            throw new FileNotFoundException("找不到采集脚本：" + script);

        var python = ResolvePythonExecutable();
        DebugLog($"任务 {job?.Id} 使用 Python {python}，启动 {Path.GetFileName(script)} {string.Join(" ", args)}");
        var start = new ProcessStartInfo(python)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        start.Environment["STOCK_ANALYSIS_RAW_DIR"] = raw;
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        start.ArgumentList.Add(script);
        foreach (var arg in args)
            start.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = start };
        var elapsed = Stopwatch.StartNew();
        var progressDirty = 0;
        string? limitMessage = null;
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            if (e.Data.StartsWith("__TRACE__ "))
                DebugLog($"任务 {job?.Id} {e.Data[10..]}");
            else
                DebugLog($"任务 {job?.Id} {e.Data}");
            if (job is not null && TryParseProgress(e.Data, out var done, out var total))
            {
                job.ProgressDone = done;
                job.ProgressTotal = total;
                Interlocked.Exchange(ref progressDirty, 1);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                DebugLog($"任务 {job?.Id} 错误输出：{e.Data}");
                var marker = e.Data.IndexOf("UpstreamLimited:", StringComparison.Ordinal);
                if (marker >= 0) limitMessage = e.Data[(marker + "UpstreamLimited:".Length)..].Trim();
            }
        };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode is 2 or 5)
        {
            throw new InvalidOperationException(
                $"无法启动 Python 解释器：{python}。请确认文件存在且可执行，或设置环境变量 Collection__PythonExecutable 指向有效的 python.exe。", ex);
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        DebugLog($"任务 {job?.Id} 脚本进程已启动，等待数据源响应");

        using var progressCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var progressTask = job is null
            ? Task.CompletedTask
            : SaveProgressLoopAsync(job, progressCts.Token, () => Interlocked.Exchange(ref progressDirty, 0) == 1);
        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw;
        }
        finally
        {
            progressCts.Cancel();
            try
            {
                await progressTask;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "等待采集进度保存任务结束失败");
            }
        }
        process.WaitForExit();
        DebugLog($"任务 {job?.Id} 脚本 {Path.GetFileName(script)} 结束，退出码 {process.ExitCode}，耗时 {elapsed.Elapsed.TotalSeconds:F1} 秒");
        if (process.ExitCode != 0 && !(allowPartial && process.ExitCode == 2))
        {
            throw new InvalidOperationException(limitMessage ?? $"采集脚本退出码 {process.ExitCode}，详情见 API 日志。");
        }
    }

    private static bool TryParseProgress(string line, out int done, out int total)
    {
        done = total = 0;
        var match = ProgressPattern.Match(line);
        if (!match.Success) return false;
        if (!int.TryParse(match.Groups[1].Value, out done) ||
            !int.TryParse(match.Groups[2].Value, out total) || total <= 0)
        {
            done = total = 0;
            return false;
        }
        return true;
    }

    private async Task SaveProgressLoopAsync(CollectionJob job, CancellationToken ct, Func<bool> consumeDirty)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (!consumeDirty()) continue;
                try
                {
                    await SaveAsync(job);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "保存采集进度 {JobId} 失败", job.Id);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 采集结束或取消，进度由最终 SaveAsync 落库。
        }
    }

    private async Task SetStageAsync(CollectionJob job, string stage)
    {
        job.Stage = stage;
        DebugLog($"任务 {job.Id} 进入阶段 {stage}");
        await SaveAsync(job);
    }

    private async Task SaveAsync(CollectionJob job)
    {
        var message = job.Message;
        if (message?.Length > 500) message = message[..500];

        await using var conn = db.Open();
        await conn.ExecuteAsync("""
            UPDATE collection_job SET stage = @Stage, status = @Status, ended_at = @EndedAt,
              start_date = @StartDate, end_date = @EndDate,
              collected = @Collected, collection_failed = @CollectionFailed, written = @Written,
              import_failed = @ImportFailed, progress_done = @ProgressDone,
              progress_total = @ProgressTotal, throttle_seconds = @IntervalSeconds,
              message = @message WHERE id = @Id
            """, new
        {
            job.Stage, job.Status, job.EndedAt, job.StartDate, job.EndDate, job.Collected, job.CollectionFailed,
            job.Written, job.ImportFailed, job.ProgressDone, job.ProgressTotal, job.IntervalSeconds,
            message, job.Id
        });
    }
}
