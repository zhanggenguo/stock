using System.Text.Json;
using StockAnalysis.Api.Data;

namespace StockAnalysis.Api.Services;

/// <summary>一次性/可重复执行的历史期补导结果。</summary>
public sealed record ShareholderHistoryImportResult(
    int Batches, int Scanned, int Imported, long Rows, int Failed, List<string> Errors);

/// <summary>
/// 把 data/collection-jobs/&lt;批次&gt;/companies/*.json 里各批次的股东数据补入 company_shareholder。
/// 每次采集任务的原始 JSON 本身就是一份时点快照；按批次号从旧到新导入，配合
/// ShareholderImporter 的 (company_id, category, report_date) 幂等粒度，可把不同报告期同时留在库里。
/// 只导股东数据，不调用 CompanyImporter.UpsertAsync，避免把 company 基本信息回退到旧批次。
/// </summary>
public sealed class ShareholderHistoryImport(Db db, IConfiguration config, ShareholderImporter importer)
{
    private readonly object _gate = new();
    private Task? _running;
    private ShareholderHistoryImportResult? _lastResult;
    private string _status = "idle";
    private DateTime? _startedAt;

    /// <summary>
    /// 后台启动补导并立即返回。全程持有服务端的 Task，不依赖 HTTP 连接存活，
    /// 避免客户端超时/断开把长时间同步请求半途掐断。
    /// </summary>
    public bool Start(IReadOnlySet<string>? companyIds = null)
    {
        lock (_gate)
        {
            if (_running is { IsCompleted: false }) return false;
            _status = "running";
            _startedAt = DateTime.Now;
            _lastResult = null;
            _running = Task.Run(async () =>
            {
                try
                {
                    var result = await ImportAsync(CancellationToken.None, companyIds);
                    lock (_gate) { _lastResult = result; _status = "done"; }
                }
                catch (Exception ex)
                {
                    lock (_gate)
                    {
                        _lastResult = new ShareholderHistoryImportResult(0, 0, 0, 0, 0, [ex.Message]);
                        _status = "failed";
                    }
                }
            });
            return true;
        }
    }

    public object Status()
    {
        lock (_gate)
        {
            return new { status = _status, startedAt = _startedAt, result = _lastResult };
        }
    }

    public async Task<ShareholderHistoryImportResult> ImportAsync(CancellationToken ct = default,
        IReadOnlySet<string>? companyIds = null)
    {
        var batches = Directory.EnumerateDirectories(ResolveJobsDirectory(config))
            .Where(d => Directory.Exists(Path.Combine(d, "companies")))
            .OrderBy(BatchId).ToList();

        var errors = new List<string>();
        var scanned = 0;
        var imported = 0;
        long rows = 0;
        await using var conn = db.Open();
        foreach (var batch in batches)
        {
            var dir = Path.Combine(batch, "companies");
            foreach (var file in Directory.EnumerateFiles(dir, "*.json").OrderBy(x => x, StringComparer.Ordinal))
            {
                // 定向补导：只处理指定公司，用于修复个别失败文件，不必全量重跑。
                if (companyIds is not null && !companyIds.Contains(Path.GetFileNameWithoutExtension(file))) continue;
                ct.ThrowIfCancellationRequested();
                scanned++;
                try
                {
                    using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(file, ct));
                    var root = doc.RootElement;
                    var fetchedAt = root.TryGetProperty("fetched_at", out var f)
                                    && f.ValueKind == JsonValueKind.String
                        ? f.GetString() ?? "" : "";
                    rows += await importer.ImportOneAsync(conn, root, fetchedAt, ct);
                    imported++;
                }
                catch (Exception ex)
                {
                    if (errors.Count < 20) errors.Add(Path.GetFileName(file) + ": " + ex.Message);
                }
            }
        }

        return new ShareholderHistoryImportResult(
            batches.Count, scanned, imported, rows, scanned - imported, errors);
    }

    /// <summary>批次号即目录名前缀数字，保证旧批次先写、新批次后覆盖同一报告期。</summary>
    private static int BatchId(string dir)
    {
        var head = Path.GetFileName(dir).Split('-')[0];
        return int.TryParse(head, out var n) ? n : int.MaxValue;
    }

    private static string ResolveJobsDirectory(IConfiguration config)
    {
        var raw = config["RawData:Directory"] ?? "data/raw/companies";
        var rawFull = Path.IsPathRooted(raw) ? raw : Path.Combine(Directory.GetCurrentDirectory(), raw);
        // .../data/raw/companies -> .../data
        var dataDir = Directory.GetParent(Directory.GetParent(rawFull)!.FullName)!.FullName;
        return Path.Combine(dataDir, "collection-jobs");
    }
}
