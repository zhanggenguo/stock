namespace StockAnalysis.Api.Models;

/// <summary>个股日成交额/成交量记录，来自东财历史 K 线的 f56/f57。</summary>
public sealed class StockTurnover
{
    public string CompanyId { get; set; } = "";
    public DateTime TradeDate { get; set; }
    public string Exchange { get; set; } = "";
    public decimal? Volume { get; set; }          // 手
    public decimal Amount { get; set; }           // 元
    public string Source { get; set; } = "EASTMONEY_KLINE";
    public string? RawHash { get; set; }
    public string FetchedAt { get; set; } = "";
}

public sealed class TurnoverImportResult
{
    public int Scanned { get; set; }
    public int Rows { get; set; }
    public int Written { get; set; }
    public bool WriteFailed { get; set; }
    public List<string> Errors { get; } = [];
}

/// <summary>全市场按交易日聚合后的一行趋势数据。</summary>
public sealed class TurnoverPoint
{
    public string DataSource { get; set; } = "";
    public bool HasVolume { get; set; }
    public DateTime TradeDate { get; set; }
    public string DateText => TradeDate.ToString("yyyy-MM-dd");
    public decimal Amount { get; set; }           // 元
    public decimal Volume { get; set; }            // 手
    public int CompanyCount { get; set; }
    public decimal AmountYi => decimal.Round(Amount / 100000000m, 2);
    /// <summary>成交量换算为亿手：手 / 1e8。</summary>
    public decimal VolumeYiShou => decimal.Round(Volume / 100000000m, 4);
    public decimal? AmountChgPct { get; set; }
    public decimal? VolumeChgPct { get; set; }
    public decimal? AmountMa5 { get; set; }        // 亿元
    public decimal? VolumeMa5 { get; set; }       // 亿手
    /// <summary>
    /// 全市场成交量加权平均成交价（元/股）= 成交额(元) ÷ (成交量(手) × 100 股/手)。
    /// 由服务端统一计算，客户端不重复推导口径；当日无成交量时为 null。
    /// </summary>
    public decimal? AvgPrice { get; set; }

    public string AmountText => AmountYi.ToString("#,##0.00") + " 亿";
    public string VolumeText => HasVolume ? VolumeYiShou.ToString("#,##0.00") + " 亿手" : "—";
    public string AvgPriceText => AvgPrice.HasValue
        ? AvgPrice.Value.ToString("0.00") + " 元/股" : "—";
    public string AmountChgText => AmountChgPct.HasValue
        ? (AmountChgPct > 0 ? "+" : "") + AmountChgPct.Value.ToString("0.00") + "%" : "—";
    public string VolumeChgText => VolumeChgPct.HasValue
        ? (VolumeChgPct > 0 ? "+" : "") + VolumeChgPct.Value.ToString("0.00") + "%" : "—";
}

public sealed class TurnoverTrendResult
{
    public List<TurnoverPoint> Items { get; set; } = [];
    public int Days => Items.Count;
    public int RowCount { get; set; }
    public string Exchange { get; set; } = "";
    public DateTime? LatestTradeDate { get; set; }
    public decimal? LatestAmountYi { get; set; }
    public decimal? LatestVolumeYiShou { get; set; }
    public decimal? AverageAmountYi { get; set; }
    public decimal? PeakAmountYi { get; set; }
    public string? PeakAmountDate { get; set; }
    public decimal? TroughAmountYi { get; set; }
}
