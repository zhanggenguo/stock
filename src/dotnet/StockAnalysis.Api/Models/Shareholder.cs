namespace StockAnalysis.Api.Models;

/// <summary>
/// 单条股东信息。category: controller(实控人) / sdgd(十大股东) / sdltgd(十大流通股东)
/// / gdrs(股东户数) / jgcc(机构持股) / jjcg(基金持股)。
/// </summary>
public sealed class Shareholder
{
    public long Id { get; set; }
    public string CompanyId { get; set; } = "";
    public string Category { get; set; } = "";
    public string? ReportDate { get; set; }
    public int? HolderRank { get; set; }
    public string? HolderName { get; set; }
    public string? HolderType { get; set; }
    public string? SharesType { get; set; }
    public decimal? HoldNum { get; set; }
    public decimal? HoldNumRatio { get; set; }
    public decimal? FreeHoldRatio { get; set; }
    public decimal? HoldNumChange { get; set; }
    public decimal? ChangeRatio { get; set; }
    public long? HolderTotalNum { get; set; }
    public string? Payload { get; set; }
    public string FetchedAt { get; set; } = "";
}

/// <summary>单只股票的股东信息聚合结果，按类别分组便于界面直接渲染。</summary>
public sealed class ShareholderBundle
{
    public string CompanyId { get; set; } = "";
    public string? FetchedAt { get; set; }
    /// <summary>该公司股东数据的全部报告期（倒序），供界面切换历史期。</summary>
    public List<string> ReportDates { get; set; } = [];
    /// <summary>本次实际使用的报告期；为空表示各表各自最新期的默认口径。</summary>
    public string? SelectedReportDate { get; set; }
    public List<Shareholder> Controller { get; set; } = [];
    public List<Shareholder> TopHolders { get; set; } = [];
    public List<Shareholder> TopFloatHolders { get; set; } = [];
    public List<Shareholder> HolderCounts { get; set; } = [];
    public List<Shareholder> Institutions { get; set; } = [];
    public List<Shareholder> Funds { get; set; } = [];
}
