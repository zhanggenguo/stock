using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Dapper;
using StockAnalysis.Api.Data;

namespace StockAnalysis.Api.Services;

public sealed record CollectionRequest(string? Type, DateOnly? StartDate, DateOnly? EndDate);

public sealed class CollectionJob
{
    public long Id { get; set; }
    public string Type { get; set; } = "";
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
    public string? Message { get; set; }
}

public sealed class CollectionJobs(
    Db db, MigrationRunner migrations, CompanyImporter companies, MarketImport market,
    IndustryQuery industries, IConfiguration config, ILogger<CollectionJobs> logger) : BackgroundService
{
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
        await _gate.WaitAsync();
        try
        {
            await InitializeAsync();
            if (_active.HasValue) return null;

            var job = new CollectionJob
            {
                Type = request.Type!,
                StartDate = request.StartDate?.ToDateTime(TimeOnly.MinValue),
                EndDate = request.EndDate?.ToDateTime(TimeOnly.MinValue),
                StartedAt = DateTime.Now
            };
            await using var conn = db.Open();
            job.Id = await conn.ExecuteScalarAsync<long>("""
                INSERT INTO collection_job (job_type, start_date, end_date, started_at, stage, status)
                VALUES (@Type, @StartDate, @EndDate, @StartedAt, @Stage, @Status);
                SELECT LAST_INSERT_ID();
                """, job);
            _active = job.Id;
            await _queue.Writer.WriteAsync(job);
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
              written AS Written, import_failed AS ImportFailed, message AS Message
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
            try
            {
                await RunAsync(job, stoppingToken);
                job.Stage = "complete";
                job.Status = job.CollectionFailed > 0 || job.ImportFailed > 0 ? "partial" : "success";
                job.Message = job.Status == "partial" ? "有效数据已入库，部分记录处理失败。" : "采集及入库完成。";
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                job.Status = "interrupted";
                job.Message = "服务停止，任务未完成。";
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "采集任务 {JobId} 在 {Stage} 失败", job.Id, job.Stage);
                job.Status = "failed";
                job.Message = ex.Message;
            }
            finally
            {
                job.EndedAt = DateTime.Now;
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
        if (root is null || !Directory.Exists(root))
            throw new InvalidOperationException("找不到采集项目目录，请设置 Collection:ProjectRoot。");

        root = Path.GetFullPath(root);
        var raw = Path.Combine(root, "data", "collection-jobs", $"{job.Id}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(raw);
        var companyScript = Path.Combine(root, "src", "phase1", "fetch_company.py");
        if (job.Type == "market")
        {
            await SetStageAsync(job, "security_list");
            await RunPythonAsync(root, raw, companyScript, ["--list-only"], ct);
        }

        await SetStageAsync(job, "collecting");
        var isCompany = job.Type == "company";
        if (isCompany)
            await RunPythonAsync(root, raw, companyScript, ["--workers", "8"], ct);
        else
            await RunPythonAsync(root, raw, Path.Combine(root, "src", "phase2", "fetch_market.py"),
                ["--start-date", job.StartDate!.Value.ToString("yyyy-MM-dd"),
                 "--end-date", job.EndDate!.Value.ToString("yyyy-MM-dd")], ct, allowPartial: true);

        var importDirectory = Path.Combine(raw, isCompany ? "companies" : "market");
        var logPath = Path.Combine(isCompany ? raw : importDirectory, "fetch_log.json");
        using (var log = JsonDocument.Parse(await File.ReadAllTextAsync(logPath, ct)))
        {
            job.Collected = log.RootElement.GetProperty("ok").GetInt32();
            job.CollectionFailed = log.RootElement.GetProperty("fail").GetInt32();
        }
        job.Written = 0;
        if (job.Collected == 0)
            throw new InvalidOperationException("本次采集没有取得有效数据。");

        await SetStageAsync(job, "importing");
        if (isCompany)
        {
            var result = await companies.ImportAsync(importDirectory, ct);
            job.Written = result.Imported;
            job.ImportFailed = result.Errors.Count;
            if (job.Written == 0)
                throw new InvalidOperationException("没有公司资料成功入库。");

            await SetStageAsync(job, "rebuilding");
            await industries.RebuildAsync("EM");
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

    private async Task RunPythonAsync(string root, string raw, string script, string[] args,
        CancellationToken ct, bool allowPartial = false)
    {
        if (!File.Exists(script))
            throw new FileNotFoundException("找不到采集脚本：" + script);

        var start = new ProcessStartInfo(config["Collection:PythonExecutable"] ?? "python")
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
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null) logger.LogInformation("采集：{Line}", e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null) logger.LogWarning("采集：{Line}", e.Data);
        };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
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
        if (process.ExitCode != 0 && !(allowPartial && process.ExitCode == 2))
            throw new InvalidOperationException($"采集脚本退出码 {process.ExitCode}，详情见 API 日志。");
    }

    private async Task SetStageAsync(CollectionJob job, string stage)
    {
        job.Stage = stage;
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
              import_failed = @ImportFailed, message = @message WHERE id = @Id
            """, new
        {
            job.Stage, job.Status, job.EndedAt, job.StartDate, job.EndDate, job.Collected, job.CollectionFailed,
            job.Written, job.ImportFailed, message, job.Id
        });
    }
}
