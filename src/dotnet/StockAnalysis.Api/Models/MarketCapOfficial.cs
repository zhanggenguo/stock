namespace StockAnalysis.Api.Models;

/// <summary>交易所官方每日总市值汇总的一行，单位元。</summary>
public sealed class MarketCapOfficialRow
{
    public DateTime TradeDate { get; set; }
    public string Exchange { get; set; } = "";
    public decimal TotalCap { get; set; }
    public decimal? FloatCap { get; set; }
    public int? ListedCount { get; set; }
    public decimal? AvgPe { get; set; }
    public string Source { get; set; } = "";
}

public sealed class MarketCapImportResult
{
    public int Rows { get; set; }
    public int Written { get; set; }
    public bool WriteFailed { get; set; }
    public List<string> Errors { get; } = [];
}

/// <summary>按交易日呈现的官方 A 股总市值趋势点。</summary>
public sealed class MarketCapPoint
{
    public DateTime TradeDate { get; set; }
    public string DateText => TradeDate.ToString("yyyy-MM-dd");
    public decimal TotalCap { get; set; }                    // 元
    public decimal? FloatCap { get; set; }                   // 元
    public decimal TotalWanYi => decimal.Round(TotalCap / 1_000_000_000_000m, 4);
    public decimal? FloatWanYi => FloatCap.HasValue
        ? decimal.Round(FloatCap.Value / 1_000_000_000_000m, 4) : null;
    public decimal TotalYi => decimal.Round(TotalCap / 100_000_000m, 2);
    public decimal? FloatYi => FloatCap.HasValue
        ? decimal.Round(FloatCap.Value / 100_000_000m, 2) : null;
    public decimal? SseTotalWanYi { get; set; }
    public decimal? SzseTotalWanYi { get; set; }
    public int? ListedCount { get; set; }
    public decimal? AvgPe { get; set; }
    public decimal? TotalChgPct { get; set; }
    public decimal? TotalMa5 { get; set; }                   // 万亿元

    public string TotalWanYiText => TotalWanYi.ToString("#,##0.00") + " 万亿";
    public string FloatWanYiText => FloatWanYi.HasValue
        ? FloatWanYi.Value.ToString("#,##0.00") + " 万亿" : "—";
    public string TotalChgText => TotalChgPct.HasValue
        ? (TotalChgPct > 0 ? "+" : "") + TotalChgPct.Value.ToString("0.00") + "%" : "—";
    public string ListedText => ListedCount.HasValue ? ListedCount.Value.ToString("#,##0") + " 家" : "—";
    public string AvgPeText => AvgPe.HasValue ? AvgPe.Value.ToString("0.00") : "—";
}

public sealed class MarketCapTrendResult
{
    public List<MarketCapPoint> Items { get; set; } = [];
    public int Days => Items.Count;
    public int RowCount { get; set; }
    public string Exchange { get; set; } = "";
    public DateTime? LatestTradeDate { get; set; }
    public decimal? LatestTotalWanYi { get; set; }
    public decimal? LatestFloatWanYi { get; set; }
    public decimal? AverageTotalWanYi { get; set; }
    public decimal? PeakTotalWanYi { get; set; }
    public string? PeakDate { get; set; }
    public decimal? TroughTotalWanYi { get; set; }
    public string? TroughDate { get; set; }
    public decimal? ChangePct { get; set; }
    public int? LatestListedCount { get; set; }
}
