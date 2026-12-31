namespace StockAnalysis.Api.Models;

/// <summary>基金主档行（与 fund 表一一对应）。</summary>
public class Fund
{
    public string FundCode { get; set; } = "";
    public string? ShortName { get; set; }
    public string? FullName { get; set; }
    public string? FundType { get; set; }
    public string? FundTypeName { get; set; }
    public string? BFundType { get; set; }
    public string? DeriveCode { get; set; }
    public string? IsListTrade { get; set; }
    public string? EstablishDate { get; set; }
    public string? FundCompany { get; set; }
    public string? Manager { get; set; }
    public string? Trustee { get; set; }
    public string? Benchmark { get; set; }
    public string? RiskLevel { get; set; }
    public decimal? EndNav { get; set; }
    public string? EndNavDate { get; set; }
    public decimal? NetNav { get; set; }
    public decimal? Nav { get; set; }
    public decimal? AccNav { get; set; }
    public decimal? NavChgRt { get; set; }
    public string? NavDate { get; set; }
    public string? Returns { get; set; }
    public string? Profile { get; set; }
    public string? Payload { get; set; }
    public string FetchedAt { get; set; } = "";
}

/// <summary>基金列表项：主档 + 最新报告期持仓汇总。</summary>
public sealed class FundListItem
{
    public string FundCode { get; set; } = "";
    public string ShortName { get; set; } = "";
    public string FundTypeName { get; set; } = "";
    public string FundCompany { get; set; } = "";
    public string Manager { get; set; } = "";
    public decimal? Nav { get; set; }
    public decimal? NavChgRt { get; set; }
    public string NavDate { get; set; } = "";
    public decimal? EndNav { get; set; }
    public decimal? Return1M { get; set; }
    public decimal? Return1Y { get; set; }
    public decimal? Return3Y { get; set; }
    public int HoldingCompanyCount { get; set; }
    public decimal? HoldingValue { get; set; }
    public string ReportDate { get; set; } = "";

    /// <summary>东财各期收益率 JSON，仅服务端用于生成业绩字段，不返回给客户端。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Returns { get; set; }

    public string NavText => Nav?.ToString("0.0000") ?? "--";
    public string ChgText => NavChgRt.HasValue ? NavChgRt.Value.ToString("0.00") + "%" : "--";
    public string EndNavText => EndNav.HasValue ? (EndNav.Value / 100000000m).ToString("0.00") + "亿" : "--";
    public string ValueText => HoldingValue.HasValue ? (HoldingValue.Value / 100000000m).ToString("0.00") + "亿" : "--";
    public string Return1YText => Return1Y.HasValue ? Return1Y.Value.ToString("0.00") + "%" : "--";
}

/// <summary>基金库统计卡。</summary>
public sealed class FundStats
{
    public int FundCount { get; set; }
    public int ProfileCount { get; set; }
    public int HoldingFundCount { get; set; }
    public long HoldingRows { get; set; }
    public int HoldingCompanyCount { get; set; }
    public string LatestReportDate { get; set; } = "";
    public string LatestNavDate { get; set; } = "";
    public int NavSeriesFunds { get; set; }
    public long NavRows { get; set; }
}

/// <summary>基金列表响应。</summary>
public sealed class FundListResult
{
    public FundStats Stats { get; set; } = new();
    public List<FundListItem> Items { get; set; } = [];
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<string> FundTypes { get; set; } = [];
    public List<string> ReportDates { get; set; } = [];
}

/// <summary>基金持股明细项（关联公司基本信息）。</summary>
public sealed class FundHoldingItem
{
    public string CompanyId { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string Exchange { get; set; } = "";
    public string IndustryEm { get; set; } = "";
    public string ReportDate { get; set; } = "";
    public decimal? HoldNum { get; set; }
    public decimal? HoldValue { get; set; }
    public decimal? NetvalueRatio { get; set; }
    public decimal? TotalSharesRatio { get; set; }

    public string HoldNumText => HoldNum.HasValue ? (HoldNum.Value / 10000m).ToString("0.00") + "万股" : "--";
    public string ValueText => HoldValue.HasValue ? (HoldValue.Value / 100000000m).ToString("0.00") + "亿" : "--";
    public string NetvalueRatioText => NetvalueRatio.HasValue ? NetvalueRatio.Value.ToString("0.00") + "%" : "--";
    public string SharesRatioText => TotalSharesRatio.HasValue ? TotalSharesRatio.Value.ToString("0.0000") + "%" : "--";
}

/// <summary>单只基金持仓明细响应。</summary>
public sealed class FundHoldingsResult
{
    public string FundCode { get; set; } = "";
    public string FundName { get; set; } = "";
    public string SelectedReportDate { get; set; } = "";
    public List<string> ReportDates { get; set; } = [];
    public int CompanyCount { get; set; }
    public decimal? TotalHoldValue { get; set; }
    public string TotalValueText => TotalHoldValue.HasValue
        ? (TotalHoldValue.Value / 100000000m).ToString("0.00") + "亿" : "--";
    public List<FundHoldingItem> Items { get; set; } = [];
}

/// <summary>基金净值序列点。</summary>
public sealed class FundNavPoint
{
    public string NavDate { get; set; } = "";
    public decimal? UnitNav { get; set; }
    public decimal? AccNav { get; set; }
    public decimal? NavChgRt { get; set; }
}

/// <summary>基金档案详情（含业绩与持仓汇总）。</summary>
public sealed class FundDetail : Fund
{
    public decimal? Return1M { get; set; }
    public decimal? Return3M { get; set; }
    public decimal? Return6M { get; set; }
    public decimal? Return1Y { get; set; }
    public decimal? Return3Y { get; set; }
    public decimal? ReturnThisYear { get; set; }
    public string? InvestTarget { get; set; }
    public string? InvestStrategy { get; set; }
    public int HoldingCompanyCount { get; set; }
    public decimal? HoldingValue { get; set; }
    public string LatestReportDate { get; set; } = "";
    public List<string> ReportDates { get; set; } = [];
}
