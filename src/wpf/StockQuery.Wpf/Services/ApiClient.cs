using System.Net.Http;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace StockQuery.Wpf.Services;

/// <summary>
/// 只通过 HTTP 调用 .NET 10 API。按 ADR-001，客户端不连接 MySQL；
/// ADR-002 仅把 UI 从 WinForms 迁移到 WPF，数据访问方式不变。
/// </summary>
public sealed class ApiClient : IApiClient
{
    private readonly HttpClient _http;

    public ApiClient(HttpClient http)
    {
        _http = http;
    }

    public string BaseUrl => _http.BaseAddress?.ToString().TrimEnd('/') ?? "";

    public Task<Health> CheckHealthAsync(CancellationToken ct = default) =>
        GetAsync<Health>("/health", ct);

    public Task<List<Company>> SearchAsync(string keyword, string exchange, int limit, string? industryId = null, CancellationToken ct = default)
    {
        string url = "/api/company?keyword=" + Uri.EscapeDataString(keyword ?? "")
            + "&exchange=" + Uri.EscapeDataString(exchange ?? "")
            + "&limit=" + limit;
        if (!string.IsNullOrEmpty(industryId))
            url += "&industryId=" + Uri.EscapeDataString(industryId);
        return GetAsync<List<Company>>(url, ct);
    }

    public Task<List<IndustryNode>> GetIndustryTreeAsync(string scheme = "EM", CancellationToken ct = default) =>
        GetAsync<List<IndustryNode>>("/api/industry/tree?scheme=" + Uri.EscapeDataString(scheme ?? "EM"), ct);

    public Task<CompanyPage> SearchCompanyPageAsync(string keyword, string exchange, int page, int pageSize,
        string? industryId = null, CancellationToken ct = default)
    {
        string url = "/api/company/paged?keyword=" + Uri.EscapeDataString(keyword ?? "")
            + "&exchange=" + Uri.EscapeDataString(exchange ?? "")
            + "&page=" + page + "&pageSize=" + pageSize;
        if (!string.IsNullOrEmpty(industryId))
            url += "&industryId=" + Uri.EscapeDataString(industryId);
        return GetAsync<CompanyPage>(url, ct);
    }

    public Task<Company> GetCompanyAsync(string companyId, CancellationToken ct = default) =>
        GetAsync<Company>("/api/company/" + Uri.EscapeDataString(companyId ?? ""), ct);

    public Task<ShareholderBundle?> GetShareholdersAsync(string companyId, string? reportDate = null, CancellationToken ct = default) =>
        GetAsync<ShareholderBundle?>("/api/company/" + Uri.EscapeDataString(companyId ?? "") + "/shareholders"
            + (string.IsNullOrEmpty(reportDate) ? "" : "?reportDate=" + Uri.EscapeDataString(reportDate)), ct);

    public Task<HolderPerspectiveResult> GetHolderPerspectiveAsync(string keyword, string holderType, string reportDate,
        int page, int pageSize, CancellationToken ct = default)
    {
        string url = "/api/holder-perspective?keyword=" + Uri.EscapeDataString(keyword ?? "")
            + "&holderType=" + Uri.EscapeDataString(holderType ?? "")
            + "&reportDate=" + Uri.EscapeDataString(reportDate ?? "")
            + "&page=" + page + "&pageSize=" + pageSize;
        return GetAsync<HolderPerspectiveResult>(url, ct);
    }

    public Task<HolderHoldingsResult?> GetHolderHoldingsAsync(string holderKey, string? reportDate = null,
        CancellationToken ct = default) =>
        GetAsync<HolderHoldingsResult?>("/api/holder-perspective/holdings?holderKey="
            + Uri.EscapeDataString(holderKey ?? "")
            + (string.IsNullOrEmpty(reportDate) ? "" : "&reportDate=" + Uri.EscapeDataString(reportDate)), ct);

    /// <summary>历史日行情，API 按交易日倒序返回；limit 默认取最近 500 条。</summary>
    public Task<List<MarketHistory>> GetMarketDailyAsync(string companyId, int limit = 500, CancellationToken ct = default)
    {
        string url = "/api/market/daily?companyId=" + Uri.EscapeDataString(companyId ?? "")
            + "&limit=" + limit;
        return GetAsync<List<MarketHistory>>(url, ct);
    }

    /// <summary>股价统计：取某个交易日区间的全市场明细，API 端 limit 上限 20000。</summary>
    public Task<List<MarketHistory>> GetMarketDailyRangeAsync(string? from, string? to, int limit, CancellationToken ct = default)
    {
        string url = "/api/market/daily?limit=" + limit;
        if (!string.IsNullOrEmpty(from)) url += "&from=" + Uri.EscapeDataString(from);
        if (!string.IsNullOrEmpty(to)) url += "&to=" + Uri.EscapeDataString(to);
        return GetAsync<List<MarketHistory>>(url, ct);
    }

    public Task<MarketStats> GetMarketStatsAsync(string? tradeDate = null, CancellationToken ct = default)
    {
        string url = "/api/market/stats";
        if (!string.IsNullOrEmpty(tradeDate))
            url += "?tradeDate=" + Uri.EscapeDataString(tradeDate);
        return GetAsync<MarketStats>(url, ct);
    }

    // ---- 信息来源目录 CRUD ----

    public Task<List<InfoSource>> GetInfoSourcesAsync(CancellationToken ct = default) =>
        GetAsync<List<InfoSource>>("/api/info-source", ct);

    public Task<InfoSource> CreateInfoSourceAsync(InfoSource item, CancellationToken ct = default) =>
        SendAsync<InfoSource>(HttpMethod.Post, "/api/info-source", ToPayload(item), ct);

    public Task<InfoSource> UpdateInfoSourceAsync(long id, InfoSource item, CancellationToken ct = default) =>
        SendAsync<InfoSource>(HttpMethod.Put, "/api/info-source/" + id, ToPayload(item), ct);

    public Task DeleteInfoSourceAsync(long id, CancellationToken ct = default) =>
        SendAsync<object>(HttpMethod.Delete, "/api/info-source/" + id, null, ct);

    /// <summary>
    /// ADR-002 迁移同时修复：旧 WinForms 只提交 3 字段导致 category/entryType/keyContent 静默丢失；
    /// 服务端 InfoSourceInput 支持 6 字段，这里完整提交。
    /// </summary>
    private static object ToPayload(InfoSource item) => new
    {
        category = item.Category,
        entryType = item.EntryType,
        siteName = item.SiteName,
        description = item.Description,
        keyContent = item.KeyContent,
        url = item.Url
    };

    public Task<Stats> GetStatsAsync(CancellationToken ct = default) =>
        GetAsync<Stats>("/api/company/stats", ct);

    public Task<List<CompanyCollectionRun>> GetCompanyCollectionRunsAsync(CancellationToken ct = default) =>
        GetAsync<List<CompanyCollectionRun>>("/api/collection/company-runs", ct);

    public Task<List<MarketCollectionDay>> GetMarketCollectionDaysAsync(CancellationToken ct = default) =>
        GetAsync<List<MarketCollectionDay>>("/api/market/status", ct);

    public Task<List<CollectionJob>> GetCollectionJobsAsync(string type, CancellationToken ct = default) =>
        GetAsync<List<CollectionJob>>("/api/collection/jobs?type=" + Uri.EscapeDataString(type), ct);

    public Task<CollectionDebugLog> GetCollectionDebugLogAsync(CancellationToken ct = default) =>
        GetAsync<CollectionDebugLog>("/api/collection/debug-log", ct);

    public Task<CollectionDebugLog> SetCollectionDebugLogAsync(bool enabled, CancellationToken ct = default) =>
        SendAsync<CollectionDebugLog>(HttpMethod.Put, "/api/collection/debug-log", new { enabled }, ct);

    public Task StartCollectionAsync(string type, DateTime? startDate, DateTime? endDate,
        double intervalSeconds, CancellationToken ct = default, string? source = null) =>
        SendAsync<JObject>(HttpMethod.Post, "/api/collection/jobs", new
        {
            type,
            startDate = startDate.HasValue ? startDate.Value.ToString("yyyy-MM-dd") : null,
            endDate = endDate.HasValue ? endDate.Value.ToString("yyyy-MM-dd") : null,
            intervalSeconds,
            source
        }, ct);

    public Task<TurnoverTrendResult> GetTurnoverTrendAsync(string? from = null, string? to = null,
        string? exchange = null, CancellationToken ct = default)
    {
        string url = "/api/market/turnover";
        if (!string.IsNullOrEmpty(from)) url += "?from=" + Uri.EscapeDataString(from);
        if (!string.IsNullOrEmpty(to)) url += (url.Contains('?') ? "&" : "?") + "to=" + Uri.EscapeDataString(to);
        if (!string.IsNullOrEmpty(exchange)) url += (url.Contains('?') ? "&" : "?") + "exchange=" + Uri.EscapeDataString(exchange);
        return GetAsync<TurnoverTrendResult>(url, ct);
    }

    public Task<MarketCapTrendResult> GetMarketCapTrendAsync(string? from = null, string? to = null,
        string? exchange = null, CancellationToken ct = default)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(from)) parts.Add("from=" + Uri.EscapeDataString(from));
        if (!string.IsNullOrEmpty(to)) parts.Add("to=" + Uri.EscapeDataString(to));
        if (!string.IsNullOrEmpty(exchange)) parts.Add("exchange=" + Uri.EscapeDataString(exchange));
        string url = "/api/market/cap-trend" + (parts.Count > 0 ? "?" + string.Join("&", parts) : "");
        return GetAsync<MarketCapTrendResult>(url, ct);
    }

    public Task<FundListResult> GetFundsAsync(string keyword, string fundType, string reportDate,
        int page, int pageSize, CancellationToken ct = default)
    {
        string url = "/api/fund?keyword=" + Uri.EscapeDataString(keyword ?? "")
            + "&fundType=" + Uri.EscapeDataString(fundType ?? "")
            + "&reportDate=" + Uri.EscapeDataString(reportDate ?? "")
            + "&page=" + page + "&pageSize=" + pageSize;
        return GetAsync<FundListResult>(url, ct);
    }

    public Task<FundDetail?> GetFundDetailAsync(string fundCode, CancellationToken ct = default) =>
        GetAsync<FundDetail?>("/api/fund/" + Uri.EscapeDataString(fundCode ?? ""), ct);

    public Task<FundHoldingsResult?> GetFundHoldingsAsync(string fundCode, string? reportDate = null,
        CancellationToken ct = default) =>
        GetAsync<FundHoldingsResult?>("/api/fund/" + Uri.EscapeDataString(fundCode ?? "") + "/holdings"
            + (string.IsNullOrEmpty(reportDate) ? "" : "?reportDate=" + Uri.EscapeDataString(reportDate)), ct);

    public Task<List<FundNavPoint>> GetFundNavAsync(string fundCode, int limit = 120, CancellationToken ct = default) =>
        GetAsync<List<FundNavPoint>>("/api/fund/" + Uri.EscapeDataString(fundCode ?? "")
            + "/nav?limit=" + limit, ct);

    public Task<List<MigrationInfo>> GetMigrationsAsync(CancellationToken ct = default) =>
        GetAsync<List<MigrationInfo>>("/api/migrate/status", ct);

    /// <summary>发送带 JSON 体的 POST/PUT/DELETE；204 空响应返回默认值。</summary>
    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        string url = (_http.BaseAddress?.ToString().TrimEnd('/') ?? "") + path;
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (body != null)
                request.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
            using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            string text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                string detail = text;
                try
                {
                    var obj = JObject.Parse(text);
                    detail = (string?)obj["message"] ?? (string?)obj["title"] ?? text;
                }
                catch (JsonException) { }
                throw new ApiException("API 请求失败（HTTP " + (int)response.StatusCode + "）：" + detail, null);
            }
            if (string.IsNullOrWhiteSpace(text)) return default!;
            return JsonConvert.DeserializeObject<T>(text)!;
        }
        catch (ApiException) { throw; }
        catch (HttpRequestException ex)
        {
            throw new ApiException("无法连接 API 服务：" + url + Environment.NewLine
                + "请先启动 .NET 10 服务（见 docs/wpf/03-复现手册.md）。", ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ApiException("API 请求超时：" + url, ex);
        }
        catch (JsonException ex)
        {
            throw new ApiException("API 返回内容无法解析，请检查接口地址：" + url, ex);
        }
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken ct)
    {
        string url = (_http.BaseAddress?.ToString().TrimEnd('/') ?? "") + path;
        try
        {
            string json = await _http.GetStringAsync(path, ct).ConfigureAwait(false);
            return JsonConvert.DeserializeObject<T>(json)!;
        }
        catch (ApiException) { throw; }
        catch (HttpRequestException ex)
        {
            throw new ApiException("无法连接 API 服务：" + url + Environment.NewLine
                + "请先启动 .NET 10 服务（见 docs/wpf/03-复现手册.md）。", ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ApiException("API 请求超时：" + url, ex);
        }
        catch (JsonException ex)
        {
            throw new ApiException("API 返回内容无法解析，请检查接口地址：" + url, ex);
        }
    }
}
