using System.Globalization;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;
using StockAnalysis.Api.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<Db>();
builder.Services.AddSingleton<MarketStatisticsQuery>();
builder.Services.AddSingleton<CompanyQuery>();
builder.Services.AddSingleton<MarketQuery>();
builder.Services.AddSingleton<ShareholderQuery>();
builder.Services.AddSingleton<HolderPerspectiveQuery>();
builder.Services.AddSingleton<FundQuery>();
builder.Services.AddSingleton<IndustryQuery>();
var app = builder.Build();

// 此宿主只映射只读查询，不启动采集、迁移或导入任务。
app.Use(async (context, next) =>
{
    try { await next(context); }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
    catch (Exception ex) when (!context.Response.HasStarted)
    {
        app.Logger.LogWarning("网页查询失败，异常类型 {ErrorType}", ex.GetType().Name);
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new { message = "数据查询暂不可用，请检查本机数据库并重试。" });
    }
});

app.MapGet("/api/market/statistics", async (MarketStatisticsQuery query, string? from, string? to, CancellationToken ct) =>
{
    if (!DateOnly.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
        || !DateOnly.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end)
        || start > end)
        return Results.BadRequest(new { message = "日期范围无效。" });
    return Results.Ok(await query.QueryAsync(start, end, ct));
});
app.MapGet("/api/company/paged", async (CompanyQuery query, string? keyword, string? exchange,
    string? industryId, int page = 1, int pageSize = 50) =>
    Results.Ok(await query.SearchPageAsync(keyword, exchange, industryId, page, pageSize)));
app.MapGet("/api/company/{companyId}", async (CompanyQuery query, string companyId) =>
    await query.GetAsync(companyId) is { } company ? Results.Ok(company) : Results.NotFound());
app.MapGet("/api/company/{companyId}/shareholders", async (ShareholderQuery query, string companyId, string? reportDate) =>
    Results.Ok(await query.GetAsync(companyId, reportDate) ?? new ShareholderBundle { CompanyId = companyId }));
app.MapGet("/api/market/daily", async (MarketQuery query, string? companyId, string? from, string? to,
    int limit = 500, CancellationToken ct = default) =>
{
    if (string.IsNullOrWhiteSpace(companyId) ||
        !DateTime.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
        !DateTime.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) || start > end)
        return Results.BadRequest(new { message = "请提供公司和有效的日期范围。" });
    return Results.Ok(await query.DailyAsync(companyId, start, end, Math.Clamp(limit, 1, 20000), ct));
});
app.MapGet("/api/industry/tree", async (IndustryQuery query) => Results.Ok(await query.TreeAsync("EM")));
app.MapGet("/api/holder-perspective", async (HolderPerspectiveQuery query, string? keyword, string? holderType,
    string? reportDate, int page = 1, int pageSize = 50) =>
    Results.Ok(await query.ListAsync(keyword, holderType, reportDate, page, pageSize)));
app.MapGet("/api/holder-perspective/holdings", async (HolderPerspectiveQuery query, string holderKey, string? reportDate) =>
    await query.GetHoldingsAsync(holderKey, reportDate) is { } holdings ? Results.Ok(holdings) : Results.NotFound());
app.MapGet("/api/fund", async (FundQuery query, string? keyword, string? fundType, string? reportDate,
    int page = 1, int pageSize = 50) => Results.Ok(await query.ListAsync(keyword, fundType, reportDate, page, pageSize)));
app.MapGet("/api/fund/{code}", async (FundQuery query, string code) =>
    await query.DetailAsync(code) is { } fund ? Results.Ok(fund) : Results.NotFound());
app.MapGet("/api/fund/{code}/holdings", async (FundQuery query, string code, string? reportDate) =>
    await query.HoldingsAsync(code, reportDate) is { } holdings ? Results.Ok(holdings) : Results.NotFound());
app.MapGet("/api/fund/{code}/nav", async (FundQuery query, string code, int limit = 120) =>
    Results.Ok(await query.NavAsync(code, limit)));

var webRoot = builder.Configuration["Web:Root"];
if (!string.IsNullOrWhiteSpace(webRoot))
{
    var directory = Path.GetFullPath(webRoot);
    var files = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(directory);
    app.Lifetime.ApplicationStopped.Register(files.Dispose);
    app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
    app.MapFallback("{*path:nonfile}", (HttpContext context) =>
        context.Request.Path.StartsWithSegments("/api")
            ? Results.NotFound()
            : Results.File(Path.Combine(directory, "index.html"), "text/html; charset=utf-8"));
}
app.Run();
