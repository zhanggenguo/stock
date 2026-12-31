namespace StockAnalysis.Api.Models;

/// <summary>股东透视列表项：一位股东（按归一化名称聚合）的持仓汇总。</summary>
public sealed class HolderPerspectiveItem
{
    public string HolderKey { get; set; } = "";
    public string HolderName { get; set; } = "";
    public string HolderType { get; set; } = "";
    public int CompanyCount { get; set; }
    public decimal? TotalValue { get; set; }
    public int MissingMarketCount { get; set; }
    public string ReportDate { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore]
    public List<string> CompanyIds { get; set; } = [];
}

/// <summary>股东透视统计卡（基于当前筛选结果的完整集合，分页前）。</summary>
public sealed class HolderPerspectiveStats
{
    public int HolderCount { get; set; }
    public int CompanyCount { get; set; }
    public decimal? TotalValue { get; set; }
    public string ReportDate { get; set; } = "";
    public string MarketTradeDate { get; set; } = "";
}

/// <summary>股东透视列表响应。</summary>
public sealed class HolderPerspectiveResult
{
    public HolderPerspectiveStats Stats { get; set; } = new();
    public List<HolderPerspectiveItem> Items { get; set; } = [];
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<string> HolderTypes { get; set; } = [];
}

/// <summary>某股东投资的一家企业的持仓明细。</summary>
public sealed class HolderHoldingItem
{
    public string HolderName { get; set; } = "";
    public string HolderTypeText { get; set; } = "";
    public string CompanyId { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string Exchange { get; set; } = "";
    public string IndustryEm { get; set; } = "";
    public string Category { get; set; } = "";
    public string CategoryText => Category == "sdgd" ? "十大股东" : Category == "sdltgd" ? "十大流通股东" : Category;
    public string ReportDate { get; set; } = "";
    public int? HolderRank { get; set; }
    public decimal? HoldNum { get; set; }
    public decimal? Ratio { get; set; }
    public decimal? MarketCap { get; set; }
    public decimal? EstimatedValue { get; set; }
    public string? TradeDate { get; set; }
    public decimal? ChangeRatio { get; set; }
}

/// <summary>某股东的全部持仓明细响应。</summary>
public sealed class HolderHoldingsResult
{
    public string HolderKey { get; set; } = "";
    public string HolderName { get; set; } = "";
    public string HolderType { get; set; } = "";
    public int CompanyCount { get; set; }
    public decimal? TotalValue { get; set; }
    public string ReportDate { get; set; } = "";
    public string MarketTradeDate { get; set; } = "";
    /// <summary>该股东在库中可用的全部报告期（倒序），供界面切换历史期。</summary>
    public List<string> ReportDates { get; set; } = [];
    public List<HolderHoldingItem> Items { get; set; } = [];
}
