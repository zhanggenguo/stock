namespace StockAnalysis.Api.Models;

// 金额使用元，比例使用百分数。缺少完整沪深数据时保留 null。
public sealed record MarketStatisticsPoint(string TradeDate, decimal? TotalCap, decimal? FloatCap,
    decimal? TurnoverAmount, decimal? TurnoverToCapPct, string? TurnoverSource);

public sealed record MarketStatisticsResult(string From, string To, IReadOnlyList<MarketStatisticsPoint> Items);

public sealed class StatisticsCapRow
{
    public DateTime TradeDate { get; set; }
    public string Exchange { get; set; } = "";
    public decimal TotalCap { get; set; }
    public decimal? FloatCap { get; set; }
}

public sealed class StatisticsTurnoverRow
{
    public DateTime TradeDate { get; set; }
    public string Exchange { get; set; } = "";
    public decimal Amount { get; set; }
    public string Source { get; set; } = "";
}
