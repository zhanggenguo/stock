using System.Net.Http;
using System.Net.Http.Json;

namespace StockQuery.Wpf.Services;

public sealed record MarketStatisticsPoint(string TradeDate, decimal? TotalCap, decimal? FloatCap,
    decimal? TurnoverAmount, decimal? TurnoverToCapPct, string? TurnoverSource);
public sealed record MarketStatisticsResult(string From, string To, List<MarketStatisticsPoint> Items);

// 独立只读客户端，保持现有桌面 API 契约不变。
public sealed class MarketStatisticsClient(HttpClient http)
{
    public async Task<MarketStatisticsResult> QueryAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var url = $"/api/market/statistics?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}";
        return await http.GetFromJsonAsync<MarketStatisticsResult>(url, ct)
            ?? throw new InvalidOperationException("统计接口返回空响应。");
    }
}
