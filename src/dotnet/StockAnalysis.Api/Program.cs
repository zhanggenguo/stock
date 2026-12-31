using Dapper;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;
using StockAnalysis.Api.Services;
using StockAnalysis.Collection;

var builder = WebApplication.CreateBuilder(args);
var statisticsOnly = builder.Configuration.GetValue<bool>("Web:StatisticsOnly");

builder.Services.AddOpenApi();
builder.Services.AddSingleton<Db>();
builder.Services.AddSingleton<MigrationRunner>();
builder.Services.AddSingleton<CompanyImporter>();
builder.Services.AddSingleton<ShareholderImporter>();
builder.Services.AddSingleton<ShareholderQuery>();
builder.Services.AddSingleton<ShareholderHistoryImport>();
builder.Services.AddSingleton<HolderPerspectiveQuery>();
builder.Services.AddSingleton<CompanyQuery>();
builder.Services.AddSingleton<IndustryQuery>();
builder.Services.AddSingleton<MarketImport>();
builder.Services.AddSingleton<MarketQuery>();
builder.Services.AddSingleton<InfoSourceService>();
builder.Services.AddSingleton<FundImport>();
builder.Services.AddSingleton<FundHoldingImport>();
builder.Services.AddSingleton<FundQuery>();
builder.Services.AddSingleton<TurnoverImport>();
builder.Services.AddSingleton<MarketCapImport>();
// 采集器自行重试并报告最终错误，避免每次可恢复的断线都由 HttpClient 输出完整异常堆栈。
builder.Services.AddHttpClient<MarketTotalsCollector>().RemoveAllLoggers();
builder.Services.AddSingleton<MarketTurnoverQuery>();
builder.Services.AddSingleton<MarketCapTrendQuery>();
builder.Services.AddSingleton<MarketStatisticsQuery>();
builder.Services.AddSingleton<CollectionJobs>();
if (!statisticsOnly)
    builder.Services.AddHostedService(sp => sp.GetRequiredService<CollectionJobs>());

var app = builder.Build();

// 网页独立运行时不启动采集任务，也不开放可能写入数据的其他 API。
if (statisticsOnly)
{
    app.Use(async (context, next) =>
    {
        var path = context.Request.Path;
        if ((path.StartsWithSegments("/api") &&
             !(path.Equals("/api/market/statistics") && HttpMethods.IsGet(context.Request.Method))) ||
            path.StartsWithSegments("/health") || path.StartsWithSegments("/openapi"))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        await next(context);
    });
}

// 可选的本机网页托管目录。未配置时保持现有 API 行为。
var webRoot = builder.Configuration["Web:Root"];
if (!string.IsNullOrWhiteSpace(webRoot))
{
    var directory = Path.GetFullPath(webRoot, app.Environment.ContentRootPath);
    if (!File.Exists(Path.Combine(directory, "index.html")))
        throw new DirectoryNotFoundException("网页目录缺少 index.html，请先构建网页。");
    var files = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(directory);
    app.Lifetime.ApplicationStopped.Register(files.Dispose);
    app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
    app.MapFallback("{*path:nonfile}", (HttpContext context) =>
    {
        if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/health"))
            return Results.NotFound();
        return Results.File(Path.Combine(directory, "index.html"), "text/html; charset=utf-8");
    });
}

if (!statisticsOnly && builder.Configuration.GetValue<bool>("Database:AutoMigrate"))
{
    using var scope = app.Services.CreateScope();
    var report = await scope.ServiceProvider.GetRequiredService<MigrationRunner>().MigrateAsync();
    if (report.HasError)
        throw new InvalidOperationException("启动时数据库迁移失败：" +
            string.Join("; ", report.Results.Where(x => x.Error is not null).Select(x => x.Error)));
}

if (!statisticsOnly && app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapGet("/health", async (Db db) =>
{
    try
    {
        await using var conn = db.Open();
        var version = await conn.ExecuteScalarAsync<string>("SELECT VERSION()");
        return Results.Ok(new { status = "ok", mysql = version });
    }
    catch (Exception ex)
    {
        return Results.Json(new { status = "error", message = ex.Message }, statusCode: 503);
    }
});

app.MapGet("/api/migrate/status", async (MigrationRunner runner) =>
    Results.Ok(await runner.StatusAsync()));

app.MapPost("/api/migrate", async (MigrationRunner runner) =>
{
    var report = await runner.MigrateAsync();
    return report.HasError ? Results.Json(report, statusCode: 500) : Results.Ok(report);
});

// 兼容旧调用：等价执行全部待应用迁移
app.MapPost("/api/company/init", async (MigrationRunner runner) =>
{
    var report = await runner.MigrateAsync();
    return report.HasError ? Results.Json(report, statusCode: 500) : Results.Ok(report);
});

static string RawPath(IConfiguration config)
{
    var rawDir = config["RawData:Directory"] ?? "data/raw/companies";
    return Path.IsPathRooted(rawDir) ? rawDir : Path.Combine(Directory.GetCurrentDirectory(), rawDir);
}

app.MapPost("/api/company/import", async (CompanyImporter importer, MigrationRunner runner, IConfiguration config, bool dryRun = false) =>
{
    if (!dryRun)
    {
        var migration = await runner.MigrateAsync();
        if (migration.HasError)
            return Results.Json(new { message = "数据库迁移失败", migration }, statusCode: 500);
    }
    var result = await importer.ImportAsync(RawPath(config), dryRun: dryRun);
    return Results.Ok(new
    {
        result.Scanned,
        result.Imported,
        errorCount = result.Errors.Count,
        errors = result.Errors.Take(20)
    });
});

// 历史报告期补导：扫描各采集批次的公司原始 JSON，只写股东表，不动 company 基本信息。
// POST 只负责启动后台任务，进度用 GET /status 查询，避免长请求被客户端断开掐断。
app.MapPost("/api/company/import-shareholder-history", async (
    ShareholderHistoryImport importer, MigrationRunner runner, string? companyIds = null) =>
{
    var migration = await runner.MigrateAsync();
    if (migration.HasError)
        return Results.Json(new { message = "数据库迁移失败", migration }, statusCode: 500);
    // companyIds 为逗号分隔的公司 ID，用于定向补导个别失败文件；留空表示全量。
    IReadOnlySet<string>? only = string.IsNullOrWhiteSpace(companyIds)
        ? null
        : companyIds.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    var started = importer.Start(only);
    return Results.Ok(new { started, alreadyRunning = !started, companyCount = only?.Count });
});

app.MapGet("/api/company/import-shareholder-history/status", (ShareholderHistoryImport importer) =>
    Results.Ok(importer.Status()));

app.MapGet("/api/company/preview", async (CompanyImporter importer, IConfiguration config, int take = 3) =>
    Results.Ok(await importer.PreviewAsync(RawPath(config), Math.Clamp(take, 1, 50))));

app.MapGet("/api/company", async (CompanyQuery query, string? keyword, string? exchange, int limit = 50, string? industryId = null, int? level = null) =>
    Results.Ok(await query.SearchAsync(keyword, exchange, limit, industryId, level)));

app.MapGet("/api/company/paged", async (CompanyQuery query, string? keyword, string? exchange,
    string? industryId, int page = 1, int pageSize = 100) =>
    Results.Ok(await query.SearchPageAsync(keyword, exchange, industryId, page, pageSize)));

app.MapGet("/api/company/{companyId}", async (CompanyQuery query, string companyId) =>
{
    var company = await query.GetAsync(companyId);
    return company is null ? Results.NotFound() : Results.Ok(company);
});

app.MapGet("/api/company/stats", async (CompanyQuery query) => Results.Ok(await query.StatsAsync()));

// 股东信息：十大股东/流通股东/股东户数/机构持股/基金持股/实控人
// 无数据时返回空聚合（HTTP 200），便于客户端统一处理。
app.MapGet("/api/company/{companyId}/shareholders", async (ShareholderQuery query, string companyId, string? reportDate = null) =>
    Results.Ok(await query.GetAsync(companyId, reportDate) ?? new StockAnalysis.Api.Models.ShareholderBundle { CompanyId = companyId }));

// 股东透视：以股东为主体反查投资的企业、比例与估算市值（时点错配估算值）
app.MapGet("/api/holder-perspective", async (HolderPerspectiveQuery query,
    string? keyword, string? holderType, string? reportDate, int page = 1, int pageSize = 50) =>
    Results.Ok(await query.ListAsync(keyword, holderType, reportDate, page, pageSize)));

app.MapGet("/api/holder-perspective/holdings", async (HolderPerspectiveQuery query,
    string holderKey, string? reportDate = null) =>
{
    var result = await query.GetHoldingsAsync(holderKey, reportDate);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

// 基金维度：主档、档案、净值序列、持股明细（源自东财基金接口 + jjcg 规范化）
static string FundRawPath(IConfiguration config)
{
    var configured = config["FundData:Directory"];
    if (!string.IsNullOrWhiteSpace(configured))
        return Path.IsPathRooted(configured) ? configured : Path.Combine(Directory.GetCurrentDirectory(), configured);
    var raw = config["RawData:Directory"] ?? "data/raw/companies";
    var rawFull = Path.IsPathRooted(raw) ? raw : Path.Combine(Directory.GetCurrentDirectory(), raw);
    return Path.Combine(Directory.GetParent(rawFull)!.FullName, "funds");
}

app.MapGet("/api/fund/stats", async (FundQuery query) => Results.Ok(await query.StatsAsync()));

app.MapGet("/api/fund", async (FundQuery query, string? keyword, string? fundType, string? reportDate,
    int page = 1, int pageSize = 50) =>
    Results.Ok(await query.ListAsync(keyword, fundType, reportDate, page, pageSize)));

app.MapGet("/api/fund/{code}", async (FundQuery query, string code) =>
{
    var fund = await query.DetailAsync(code);
    return fund is null ? Results.NotFound() : Results.Ok(fund);
});

app.MapGet("/api/fund/{code}/holdings", async (FundQuery query, string code, string? reportDate = null) =>
{
    var result = await query.HoldingsAsync(code, reportDate);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

app.MapGet("/api/fund/{code}/nav", async (FundQuery query, string code, int limit = 120) =>
    Results.Ok(await query.NavAsync(code, limit)));

app.MapGet("/api/company/{companyId}/fund-holders", async (FundQuery query, string companyId, string? reportDate = null) =>
    Results.Ok(await query.CompanyFundHoldersAsync(companyId, reportDate)));

// 采集脚本只写 data/raw/funds/*.json，这里负责解析入库；directory 可指定某个采集批次。
app.MapPost("/api/fund/import", async (FundImport importer, IConfiguration config, string? directory = null) =>
{
    var result = await importer.ImportAsync(
        string.IsNullOrWhiteSpace(directory) ? FundRawPath(config) : directory);
    return result.Failed > 0 ? Results.Json(result, statusCode: 500) : Results.Ok(result);
});

// 从 company_shareholder 的 jjcg payload 规范化基金持股，幂等可重复执行。
app.MapPost("/api/fund/rebuild-holdings", async (FundHoldingImport importer) =>
    Results.Ok(await importer.ImportAsync()));

// 行业树：节点带直属数与含后代总数
app.MapGet("/api/industry/tree", async (IndustryQuery query, string scheme = "EM") =>
    Results.Ok(await query.TreeAsync(scheme)));

// 行业映射重建：import 之后调用，幂等
app.MapPost("/api/industry/rebuild", async (IndustryQuery query, string scheme = "EM") =>
{
    try
    {
        return Results.Ok(await query.RebuildAsync(scheme));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { message = ex.Message });
    }
});

static string MarketRawPath(IConfiguration config)
{
    var rawDir = config["MarketData:Directory"] ?? "data/raw/market";
    return Path.IsPathRooted(rawDir) ? rawDir : Path.Combine(Directory.GetCurrentDirectory(), rawDir);
}

static string TurnoverRawPath(IConfiguration config)
{
    var rawDir = config["TurnoverData:Directory"] ?? "data/raw/turnover";
    return Path.IsPathRooted(rawDir) ? rawDir : Path.Combine(Directory.GetCurrentDirectory(), rawDir);
}

static DateTime? ParseDate(string? text) =>
    DateTime.TryParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
        System.Globalization.DateTimeStyles.None, out var d) ? d : null;

// 第二阶段：日市值采集入库，按 (company_id, trade_date) 幂等
app.MapPost("/api/market/import", async (MarketImport importer, MigrationRunner runner,
    IConfiguration config, string? tradeDate = null) =>
{
    var migration = await runner.MigrateAsync();
    if (migration.HasError)
        return Results.Json(new { message = "数据库迁移失败", migration }, statusCode: 500);
    var result = await importer.ImportAsync(MarketRawPath(config), tradeDate);
    if (result.WriteFailed)
        return Results.Json(new
        {
            message = "行情入库失败，已提交的批次保留。",
            result.Written,
            errorCount = result.Errors.Count
        }, statusCode: 500);

    return Results.Ok(new
    {
        result.Scanned,
        result.Rows,
        result.Written,
        result.TradeDate,
        errorCount = result.Errors.Count,
        errors = result.Errors.Take(20)
    });
});

app.MapGet("/api/market/daily", async (MarketQuery query, string? companyId, string? from,
    string? to, int limit = 500) =>
    Results.Ok(await query.DailyAsync(companyId, ParseDate(from), ParseDate(to), limit)));

app.MapGet("/api/market/stats", async (MarketQuery query, string? tradeDate) =>
    Results.Ok(await query.StatsAsync(ParseDate(tradeDate))));

app.MapGet("/api/market/status", async (MarketQuery query) => Results.Ok(await query.StatusAsync()));

// 全市场逐日成交额/成交量趋势：服务端按 trade_date 聚合 V012 表，支持日期区间与交易所筛选。
app.MapGet("/api/market/turnover", async (MarketTurnoverQuery query, MigrationRunner runner, string? from, string? to, string? exchange) =>
{
    var migration = await runner.MigrateAsync();
    if (migration.HasError)
        return Results.Json(new { message = "数据库迁移失败", migration }, statusCode: 500);
    return Results.Ok(await query.TrendAsync(ParseDate(from), ParseDate(to), exchange));
});

// 运维补导：把某个采集批次目录（默认 data/raw/turnover）的原始 JSON 幂等入库。
app.MapPost("/api/market/turnover/import", async (TurnoverImport importer, MigrationRunner runner,
    IConfiguration config, string? directory = null) =>
{
    var migration = await runner.MigrateAsync();
    if (migration.HasError)
        return Results.Json(new { message = "数据库迁移失败", migration }, statusCode: 500);
    var result = await importer.ImportAsync(
        string.IsNullOrWhiteSpace(directory) ? TurnoverRawPath(config) : directory);
    return result.WriteFailed ? Results.Json(result, statusCode: 500) : Results.Ok(result);
});

// 官方总市值趋势：直接读取沪深交易所每日汇总，不按个股回算。
app.MapGet("/api/market/cap-trend", async (MarketCapTrendQuery query, MigrationRunner runner,
    string? from, string? to, string? exchange) =>
{
    var migration = await runner.MigrateAsync();
    if (migration.HasError)
        return Results.Json(new { message = "数据库迁移失败", migration }, statusCode: 500);
    return Results.Ok(await query.TrendAsync(ParseDate(from), ParseDate(to), exchange));
});

app.MapGet("/api/collection/company-runs", async (CollectionJobs jobs) =>
    Results.Ok(await jobs.CompanyRunsAsync()));

app.MapGet("/api/collection/debug-log", (CollectionJobs jobs) => Results.Ok(jobs.GetDebugLog()));
app.MapPut("/api/collection/debug-log", (CollectionJobs jobs, CollectionDebugRequest request) =>
{
    jobs.SetDebugEnabled(request.Enabled);
    return Results.Ok(jobs.GetDebugLog());
});

app.MapGet("/api/collection/jobs", async (CollectionJobs jobs, string type) =>
    type is "company" or "market" or "fund" or "turnover" or "marketcap"
        ? Results.Ok(await jobs.ListAsync(type))
        : Results.BadRequest(new { message = "任务类型须为 company、market、fund、turnover 或 marketcap。" }));

app.MapPost("/api/collection/jobs", async (CollectionJobs jobs, CollectionRequest request) =>
{
    if (request.Source is not null && (request.Type != "turnover" || request.Source is not ("official" or "tdx")))
        return Results.BadRequest(new { message = "不支持的数据源。" });
    if (request.Type is not ("company" or "market" or "fund" or "turnover" or "marketcap") ||
        (request.Type == "market" && (request.StartDate is null || request.EndDate is null ||
            request.StartDate > request.EndDate || request.EndDate > DateOnly.FromDateTime(DateTime.Today))) ||
        (request.Type is "turnover" or "marketcap" && ((request.StartDate is null) != (request.EndDate is null) ||
            request.StartDate > request.EndDate || request.EndDate > DateOnly.FromDateTime(DateTime.Today))) ||
        (request.Type is "company" or "fund" && (request.StartDate is not null || request.EndDate is not null)))
        return Results.BadRequest(new { message = "股价与成交额、总市值采集日期需成对提供，开始日期不能晚于结束日期，结束日期不能晚于今天。" });
    if (request.IntervalSeconds.HasValue &&
        (!double.IsFinite(request.IntervalSeconds.Value) || request.IntervalSeconds.Value < 0 || request.IntervalSeconds.Value > 10))
        return Results.BadRequest(new { message = "请求间隔须在 0 到 10 秒之间。" });

    var job = await jobs.QueueAsync(request);
    return job is null
        ? Results.Conflict(new { message = "已有采集任务在运行，请等待完成。" })
        : Results.Accepted($"/api/collection/jobs?type={request.Type}", new { job.Id });
});

// 信息来源目录：完整 CRUD + 文档批量导入。Schema 由 SQL 迁移管理，服务首次使用时自动执行迁移器（幂等）。
app.MapGet("/api/info-source", async (InfoSourceService service, string? category) =>
    Results.Ok(await service.ListAsync(category)));

app.MapPost("/api/info-source/import", async (InfoSourceService service, InfoSourceImportItem[] items) =>
{
    try
    {
        return Results.Ok(await service.ImportAsync(items));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { message = ex.Message });
    }
});

app.MapGet("/api/info-source/{id:long}", async (InfoSourceService service, long id) =>
{
    var item = await service.GetAsync(id);
    return item is null ? Results.NotFound() : Results.Ok(item);
});

app.MapPost("/api/info-source", async (InfoSourceService service, InfoSourceInput input) =>
{
    try
    {
        var id = await service.CreateAsync(input);
        return Results.Created($"/api/info-source/{id}", await service.GetAsync(id));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { message = ex.Message });
    }
});

app.MapPut("/api/info-source/{id:long}", async (InfoSourceService service, long id, InfoSourceInput input) =>
{
    try
    {
        if (!await service.UpdateAsync(id, input)) return Results.NotFound();
        return Results.Ok(await service.GetAsync(id));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { message = ex.Message });
    }
});

app.MapDelete("/api/info-source/{id:long}", async (InfoSourceService service, long id) =>
    await service.DeleteAsync(id) ? Results.NoContent() : Results.NotFound());

// 统计页面只读查询，不触发迁移或采集。
app.MapGet("/api/market/statistics", async (IServiceProvider services, string? from, string? to,
    CancellationToken ct, ILogger<MarketStatisticsQuery> logger) =>
{
    const string format = "yyyy-MM-dd";
    var culture = System.Globalization.CultureInfo.InvariantCulture;
    if (!DateOnly.TryParseExact(from, format, culture, System.Globalization.DateTimeStyles.None, out var start)
        || !DateOnly.TryParseExact(to, format, culture, System.Globalization.DateTimeStyles.None, out var end)
        || start > end)
        return Results.BadRequest(new { message = "请提供有效的起止日期，格式为 yyyy-MM-dd，且开始日期不能晚于结束日期。" });
    try
    {
        var query = services.GetRequiredService<MarketStatisticsQuery>();
        return Results.Ok(await query.QueryAsync(start, end, ct));
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
    catch (Exception ex)
    {
        logger.LogError("统计数据查询失败，异常类型 {ErrorType}", ex.GetType().Name);
        return Results.Problem("统计数据暂不可用，请检查数据库连接和表结构。", statusCode: 503);
    }
});

app.Run();
