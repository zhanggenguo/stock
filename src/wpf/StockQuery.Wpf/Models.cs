using Newtonsoft.Json;

namespace StockQuery.Wpf;

public sealed class CompanyPage
{
    [JsonProperty("items")] public List<Company> Items { get; set; } = new();
    [JsonProperty("total")] public int Total { get; set; }
    [JsonProperty("page")] public int Page { get; set; }
    [JsonProperty("pageSize")] public int PageSize { get; set; }
    [JsonProperty("totalPages")] public int TotalPages { get; set; }
}

/// <summary>公司列表/详情。字段对应 .NET 10 API 的 Company 输出。ADR-001：只经 HTTP 获取。</summary>
public sealed class Company
{
    [JsonProperty("companyId")] public string CompanyId { get; set; } = "";
    [JsonProperty("code")] public string Code { get; set; } = "";
    [JsonProperty("exchange")] public string Exchange { get; set; } = "";
    [JsonProperty("board")] public string Board { get; set; } = "";
    [JsonProperty("name")] public string Name { get; set; } = "";
    [JsonProperty("nameFull")] public string NameFull { get; set; } = "";
    [JsonProperty("nameEn")] public string NameEn { get; set; } = "";
    [JsonProperty("formerNames")] public string FormerNames { get; set; } = "";
    [JsonProperty("listDate")] public string ListDate { get; set; } = "";
    [JsonProperty("foundDate")] public string FoundDate { get; set; } = "";
    [JsonProperty("industryEm")] public string IndustryEm { get; set; } = "";
    [JsonProperty("industryCsrc")] public string IndustryCsrc { get; set; } = "";
    [JsonProperty("province")] public string Province { get; set; } = "";
    [JsonProperty("legalPerson")] public string LegalPerson { get; set; } = "";
    [JsonProperty("chairman")] public string Chairman { get; set; } = "";
    [JsonProperty("president")] public string President { get; set; } = "";
    [JsonProperty("secretary")] public string Secretary { get; set; } = "";
    [JsonProperty("actualController")] public string ActualController { get; set; } = "";
    [JsonProperty("regCapitalWan")] public decimal? RegCapitalWan { get; set; }
    [JsonProperty("empNum")] public int? EmpNum { get; set; }
    [JsonProperty("auditor")] public string Auditor { get; set; } = "";
    [JsonProperty("lawFirm")] public string LawFirm { get; set; } = "";
    [JsonProperty("website")] public string Website { get; set; } = "";
    [JsonProperty("tel")] public string Tel { get; set; } = "";
    [JsonProperty("email")] public string Email { get; set; } = "";
    [JsonProperty("address")] public string Address { get; set; } = "";
    [JsonProperty("regAddress")] public string RegAddress { get; set; } = "";
    [JsonProperty("issuePrice")] public decimal? IssuePrice { get; set; }
    [JsonProperty("parValue")] public decimal? ParValue { get; set; }
    [JsonProperty("totalIssueNum")] public decimal? TotalIssueNum { get; set; }
    [JsonProperty("profile")] public string Profile { get; set; } = "";
    [JsonProperty("businessScope")] public string BusinessScope { get; set; } = "";
    [JsonProperty("sourceUrl")] public string SourceUrl { get; set; } = "";
    [JsonProperty("fetchedAt")] public string FetchedAt { get; set; } = "";
    [JsonProperty("rawHash")] public string RawHash { get; set; } = "";
}

/// <summary>日市值/行情记录。对应 GET /api/market/daily。</summary>
public sealed class MarketHistory
{
    [JsonProperty("id")] public long Id { get; set; }
    [JsonProperty("companyId")] public string CompanyId { get; set; } = "";
    [JsonProperty("tradeDate")] public DateTime TradeDate { get; set; }
    [JsonProperty("exchange")] public string Exchange { get; set; } = "";
    [JsonProperty("close")] public decimal Close { get; set; }
    [JsonProperty("pctChange")] public decimal? PctChange { get; set; }
    [JsonProperty("amplitude")] public decimal? Amplitude { get; set; }
    [JsonProperty("volume")] public decimal? Volume { get; set; }
    [JsonProperty("amount")] public decimal? Amount { get; set; }
    [JsonProperty("turnoverRate")] public decimal? TurnoverRate { get; set; }
    [JsonProperty("totalShares")] public decimal? TotalShares { get; set; }
    [JsonProperty("floatShares")] public decimal? FloatShares { get; set; }
    [JsonProperty("totalMarketCap")] public decimal TotalMarketCap { get; set; }
    [JsonProperty("floatMarketCap")] public decimal? FloatMarketCap { get; set; }
    [JsonProperty("peTtm")] public decimal? PeTtm { get; set; }
    [JsonProperty("peStatic")] public decimal? PeStatic { get; set; }
    [JsonProperty("peDynamic")] public decimal? PeDynamic { get; set; }
    [JsonProperty("pb")] public decimal? Pb { get; set; }
    [JsonProperty("psTtm")] public decimal? PsTtm { get; set; }
    [JsonProperty("dividendYield")] public decimal? DividendYield { get; set; }
    [JsonProperty("isSuspended")] public bool IsSuspended { get; set; }
    [JsonProperty("sharesAsOf")] public DateTime? SharesAsOf { get; set; }
    [JsonProperty("qualityFlag")] public string QualityFlag { get; set; } = "";
    [JsonProperty("source")] public string Source { get; set; } = "";
    [JsonProperty("sourceUrl")] public string SourceUrl { get; set; } = "";
    [JsonProperty("rawHash")] public string RawHash { get; set; } = "";
    [JsonProperty("fetchedAt")] public string FetchedAt { get; set; } = "";

    // 服务端市值单位是“元”，表格按“亿元”展示；只读计算属性，不参与序列化。
    [JsonIgnore] public decimal? TotalMarketCapYi => TotalMarketCap / 100000000m;
    [JsonIgnore] public decimal? FloatMarketCapYi => FloatMarketCap / 100000000m;
}

/// <summary>信息来源目录条目，对应 POST/PUT /api/info-source 的输入输出。</summary>
public sealed class InfoSource
{
    [JsonProperty("id")] public long Id { get; set; }
    [JsonProperty("category")] public string Category { get; set; } = "";
    [JsonProperty("entryType")] public string EntryType { get; set; } = "";
    [JsonProperty("siteName")] public string SiteName { get; set; } = "";
    [JsonProperty("description")] public string Description { get; set; } = "";
    [JsonProperty("keyContent")] public string KeyContent { get; set; } = "";
    [JsonProperty("url")] public string Url { get; set; } = "";
    [JsonProperty("sortOrder")] public int SortOrder { get; set; }
    [JsonProperty("createdAt")] public string CreatedAt { get; set; } = "";
    [JsonProperty("updatedAt")] public string UpdatedAt { get; set; } = "";
}

public sealed class Stats
{
    [JsonProperty("total")] public int Total { get; set; }
    [JsonProperty("latestFetchedAt")] public string LatestFetchedAt { get; set; } = "";
    [JsonProperty("byExchange")] public List<ExchangeCount> ByExchange { get; set; } = new();
}

public sealed class ExchangeCount
{
    [JsonProperty("exchange")] public string Exchange { get; set; } = "";
    [JsonProperty("count")] public int Count { get; set; }
}

/// <summary>行业树节点。TotalCount 含自身及全部后代公司数。</summary>
public sealed class IndustryNode
{
    [JsonProperty("industryId")] public string IndustryId { get; set; } = "";
    [JsonProperty("scheme")] public string Scheme { get; set; } = "";
    [JsonProperty("level")] public int Level { get; set; }
    [JsonProperty("parentId")] public string ParentId { get; set; } = "";
    [JsonProperty("name")] public string Name { get; set; } = "";
    [JsonProperty("directCount")] public int DirectCount { get; set; }
    [JsonProperty("totalCount")] public int TotalCount { get; set; }
}

public sealed class Health
{
    [JsonProperty("status")] public string Status { get; set; } = "";
    [JsonProperty("mysql")] public string Mysql { get; set; } = "";
}

public sealed class MigrationInfo
{
    [JsonProperty("version")] public int Version { get; set; }
    [JsonProperty("name")] public string Name { get; set; } = "";
    [JsonProperty("checksum")] public string Checksum { get; set; } = "";
    [JsonProperty("state")] public string State { get; set; } = "";
    [JsonProperty("appliedAt")] public string AppliedAt { get; set; } = "";
}

/// <summary>基础信息采集批次（GET /api/collection/company-runs）。</summary>
public sealed class CompanyCollectionRun
{
    [JsonProperty("fetchedAt")] public string FetchedAt { get; set; } = "";
    [JsonProperty("source")] public string Source { get; set; } = "";
    [JsonProperty("total")] public int Total { get; set; }
    [JsonProperty("ok")] public int Ok { get; set; }
    [JsonProperty("fail")] public int Fail { get; set; }
    [JsonProperty("note")] public string Note { get; set; } = "";
}

/// <summary>股价行情已入库交易日（GET /api/market/status）。</summary>
public sealed class MarketCollectionDay
{
    [JsonProperty("tradeDate")] public DateTime TradeDate { get; set; }
    [JsonProperty("rowCount")] public int RowCount { get; set; }

    [JsonIgnore] public string DateText => TradeDate.ToString("yyyy-MM-dd");
}

/// <summary>股价统计卡（GET /api/market/stats）。市值单位为元，界面按亿元显示。</summary>
public sealed class MarketStats
{
    [JsonProperty("tradeDate")] public DateTime TradeDate { get; set; }
    [JsonProperty("companies")] public int Companies { get; set; }
    [JsonProperty("totalMarketCap")] public decimal? TotalMarketCap { get; set; }
    [JsonProperty("floatMarketCap")] public decimal? FloatMarketCap { get; set; }
    [JsonProperty("medianMarketCap")] public decimal? MedianMarketCap { get; set; }
}

/// <summary>股价统计的分布行（涨跌分布 / 市值区间分布）。</summary>
public sealed class PriceStatBucket
{
    public string Label { get; set; } = "";
    public int Count { get; set; }
    [JsonIgnore] public string PercentText { get; set; } = "";
}

/// <summary>股价统计榜单行；数值列保留原始数值供 DataGrid 排序，显示列单独格式化。</summary>
public sealed class PriceStatRow
{
    public string CompanyId { get; set; } = "";
    public decimal Close { get; set; }
    public decimal? PctChange { get; set; }
    public decimal TotalMarketCapYi { get; set; }
    public decimal? AmountYi { get; set; }
    public decimal? TurnoverRate { get; set; }

    [JsonIgnore] public string CloseText => Close.ToString("0.00");
    [JsonIgnore] public string PctChangeText => PctChange is { } p
        ? (p > 0 ? "+" : "") + p.ToString("0.00") + "%" : "";
    [JsonIgnore] public string TotalMarketCapText => TotalMarketCapYi.ToString("#,##0.00");
    [JsonIgnore] public string AmountText => AmountYi.HasValue ? AmountYi.Value.ToString("#,##0.00") : "";
    [JsonIgnore] public string TurnoverText => TurnoverRate.HasValue ? TurnoverRate.Value.ToString("0.00") + "%" : "";
}

/// <summary>手动采集任务（GET/POST /api/collection/jobs）。</summary>
  public sealed class CollectionDebugLog
  {
      [JsonProperty("enabled")] public bool Enabled { get; set; }
      [JsonProperty("lines")] public List<string> Lines { get; set; } = new();
  }

  public sealed class CollectionJob
{
    [JsonProperty("id")] public long Id { get; set; }
    [JsonProperty("startDate")] public DateTime? StartDate { get; set; }
    [JsonProperty("endDate")] public DateTime? EndDate { get; set; }
    [JsonProperty("startedAt")] public DateTime StartedAt { get; set; }
    [JsonProperty("endedAt")] public DateTime? EndedAt { get; set; }
    [JsonProperty("stage")] public string Stage { get; set; } = "";
    [JsonProperty("status")] public string Status { get; set; } = "";
    [JsonProperty("collected")] public int? Collected { get; set; }
    [JsonProperty("collectionFailed")] public int? CollectionFailed { get; set; }
    [JsonProperty("written")] public int? Written { get; set; }
    [JsonProperty("importFailed")] public int? ImportFailed { get; set; }
    [JsonProperty("progressDone")] public int? ProgressDone { get; set; }
    [JsonProperty("progressTotal")] public int? ProgressTotal { get; set; }
    [JsonProperty("progressPercent")] public int? ProgressPercent { get; set; }
    [JsonProperty("intervalSeconds")] public double? IntervalSeconds { get; set; }
    [JsonProperty("message")] public string Message { get; set; } = "";

    [JsonIgnore] public string ProgressText => ProgressDone.HasValue && ProgressTotal.GetValueOrDefault() > 0
        ? ProgressDone.Value + "/" + ProgressTotal.GetValueOrDefault() + "（" + ProgressPercent.GetValueOrDefault() + "%）"
        : "";

    [JsonIgnore] public string DateRange => StartDate.HasValue && EndDate.HasValue
        ? StartDate.Value.ToString("yyyy-MM-dd") + " 至 " + EndDate.Value.ToString("yyyy-MM-dd") : "";

    [JsonIgnore] public string StatusText => Status switch
    {
        "running" => "执行中",
        "success" => "成功",
        "partial" => "部分成功",
        "failed" => "失败",
        "interrupted" => "已中断",
        _ => Status
    };

    [JsonIgnore] public string StageText => Stage switch
    {
        "queued" => "等待开始",
        "security_list" => "获取证券清单",
        "collecting" => "采集数据",
        "importing" => "写入数据库",
        "rebuilding" => "重建行业映射",
        "complete" => "完成",
        _ => Stage
    };
}

/// <summary>单条股东信息（GET /api/company/{id}/shareholders）。</summary>
public sealed class Shareholder
{
    [JsonProperty("id")] public long Id { get; set; }
    [JsonProperty("companyId")] public string CompanyId { get; set; } = "";
    [JsonProperty("category")] public string Category { get; set; } = "";
    [JsonProperty("reportDate")] public string ReportDate { get; set; } = "";
    [JsonProperty("holderRank")] public int? HolderRank { get; set; }
    [JsonProperty("holderName")] public string HolderName { get; set; } = "";
    [JsonProperty("holderType")] public string HolderType { get; set; } = "";
    [JsonProperty("sharesType")] public string SharesType { get; set; } = "";
    [JsonProperty("holdNum")] public decimal? HoldNum { get; set; }
    [JsonProperty("holdNumRatio")] public decimal? HoldNumRatio { get; set; }
    [JsonProperty("freeHoldRatio")] public decimal? FreeHoldRatio { get; set; }
    [JsonProperty("holdNumChange")] public decimal? HoldNumChange { get; set; }
    [JsonProperty("changeRatio")] public decimal? ChangeRatio { get; set; }
    [JsonProperty("holderTotalNum")] public long? HolderTotalNum { get; set; }
    [JsonProperty("fetchedAt")] public string FetchedAt { get; set; } = "";

    [JsonIgnore] public string RankText => HolderRank?.ToString() ?? "";
    [JsonIgnore] public string HoldNumText => HoldNum.HasValue ? HoldNum.Value.ToString("#,##0") : "";
    [JsonIgnore] public string RatioText => (HoldNumRatio ?? FreeHoldRatio) is { } r ? r.ToString("0.00") : "";
    [JsonIgnore] public string HolderTotalText => HolderTotalNum.HasValue ? HolderTotalNum.Value.ToString("#,##0") : "";
    [JsonIgnore] public string ChangeText => ChangeRatio is { } c ? c.ToString("0.00") : "";
}

/// <summary>单只股票的股东信息聚合（按类别分组）。</summary>
public sealed class ShareholderBundle
{
    [JsonProperty("companyId")] public string CompanyId { get; set; } = "";
    [JsonProperty("fetchedAt")] public string FetchedAt { get; set; } = "";
    [JsonProperty("reportDates")] public List<string> ReportDates { get; set; } = new();
    [JsonProperty("selectedReportDate")] public string? SelectedReportDate { get; set; }
    [JsonProperty("controller")] public List<Shareholder> Controller { get; set; } = new();
    [JsonProperty("topHolders")] public List<Shareholder> TopHolders { get; set; } = new();
    [JsonProperty("topFloatHolders")] public List<Shareholder> TopFloatHolders { get; set; } = new();
    [JsonProperty("holderCounts")] public List<Shareholder> HolderCounts { get; set; } = new();
    [JsonProperty("institutions")] public List<Shareholder> Institutions { get; set; } = new();
    [JsonProperty("funds")] public List<Shareholder> Funds { get; set; } = new();
}

/// <summary>股东透视列表项：一位股东（归一化后）的持仓汇总。</summary>
public sealed class HolderPerspectiveItem
{
    [JsonProperty("holderKey")] public string HolderKey { get; set; } = "";
    [JsonProperty("holderName")] public string HolderName { get; set; } = "";
    [JsonProperty("holderType")] public string HolderType { get; set; } = "";
    [JsonProperty("companyCount")] public int CompanyCount { get; set; }
    [JsonProperty("totalValue")] public decimal? TotalValue { get; set; }
    [JsonProperty("missingMarketCount")] public int MissingMarketCount { get; set; }
    [JsonProperty("reportDate")] public string ReportDate { get; set; } = "";

    [JsonIgnore] public string ValueText => TotalValue.HasValue
        ? "¥" + (TotalValue.Value / 100000000m).ToString("#,##0.00") + " 亿" : "暂无行情";
    [JsonIgnore] public string MarketNote => MissingMarketCount > 0 ? "（" + MissingMarketCount + " 家缺行情）" : "";
}

/// <summary>某股东投资的一家企业的持仓明细。</summary>
public sealed class HolderHoldingItem
{
    [JsonProperty("holderName")] public string HolderName { get; set; } = "";
    [JsonProperty("holderTypeText")] public string HolderTypeText { get; set; } = "";
    [JsonProperty("companyId")] public string CompanyId { get; set; } = "";
    [JsonProperty("companyName")] public string CompanyName { get; set; } = "";
    [JsonProperty("exchange")] public string Exchange { get; set; } = "";
    [JsonProperty("industryEm")] public string IndustryEm { get; set; } = "";
    [JsonProperty("category")] public string Category { get; set; } = "";
    [JsonProperty("categoryText")] public string CategoryText { get; set; } = "";
    [JsonProperty("reportDate")] public string ReportDate { get; set; } = "";
    [JsonProperty("holderRank")] public int? HolderRank { get; set; }
    [JsonProperty("holdNum")] public decimal? HoldNum { get; set; }
    [JsonProperty("ratio")] public decimal? Ratio { get; set; }
    [JsonProperty("marketCap")] public decimal? MarketCap { get; set; }
    [JsonProperty("estimatedValue")] public decimal? EstimatedValue { get; set; }
    [JsonProperty("tradeDate")] public string TradeDate { get; set; } = "";
    [JsonProperty("changeRatio")] public decimal? ChangeRatio { get; set; }

    [JsonIgnore] public string RatioText => Ratio.HasValue ? Ratio.Value.ToString("0.00") + "%" : "";
    [JsonIgnore] public string ValueText => EstimatedValue.HasValue
        ? "¥" + (EstimatedValue.Value / 100000000m).ToString("#,##0.00") + " 亿" : "暂无行情";
    [JsonIgnore] public string ChangeText => ChangeRatio is { } c
        ? (c > 0 ? "+" : "") + c.ToString("0.00") + "%" : "";
    [JsonIgnore] public string HoldNumText => HoldNum.HasValue ? HoldNum.Value.ToString("#,##0") : "";
}

/// <summary>股东透视统计卡。</summary>
public sealed class HolderPerspectiveStats
{
    [JsonProperty("holderCount")] public int HolderCount { get; set; }
    [JsonProperty("companyCount")] public int CompanyCount { get; set; }
    [JsonProperty("totalValue")] public decimal? TotalValue { get; set; }
    [JsonProperty("reportDate")] public string ReportDate { get; set; } = "";
    [JsonProperty("marketTradeDate")] public string MarketTradeDate { get; set; } = "";

    [JsonIgnore] public string TotalValueText => TotalValue.HasValue
        ? "¥" + (TotalValue.Value / 100000000m).ToString("#,##0.00") + " 亿" : "暂无行情";
}

/// <summary>股东透视列表响应。</summary>
public sealed class HolderPerspectiveResult
{
    [JsonProperty("stats")] public HolderPerspectiveStats Stats { get; set; } = new();
    [JsonProperty("items")] public List<HolderPerspectiveItem> Items { get; set; } = new();
    [JsonProperty("total")] public int Total { get; set; }
    [JsonProperty("page")] public int Page { get; set; }
    [JsonProperty("pageSize")] public int PageSize { get; set; }
    [JsonProperty("holderTypes")] public List<string> HolderTypes { get; set; } = new();
}

/// <summary>某股东的全部持仓明细响应。</summary>
public sealed class HolderHoldingsResult
{
    [JsonProperty("holderKey")] public string HolderKey { get; set; } = "";
    [JsonProperty("holderName")] public string HolderName { get; set; } = "";
    [JsonProperty("holderType")] public string HolderType { get; set; } = "";
    [JsonProperty("companyCount")] public int CompanyCount { get; set; }
    [JsonProperty("totalValue")] public decimal? TotalValue { get; set; }
    [JsonProperty("reportDate")] public string ReportDate { get; set; } = "";
    [JsonProperty("marketTradeDate")] public string MarketTradeDate { get; set; } = "";
    [JsonProperty("reportDates")] public List<string> ReportDates { get; set; } = new();
    [JsonProperty("items")] public List<HolderHoldingItem> Items { get; set; } = new();
}

/// <summary>基金库统计卡（GET /api/fund/stats 与 /api/fund 响应）。</summary>
public sealed class FundStats
{
    [JsonProperty("fundCount")] public int FundCount { get; set; }
    [JsonProperty("profileCount")] public int ProfileCount { get; set; }
    [JsonProperty("holdingFundCount")] public int HoldingFundCount { get; set; }
    [JsonProperty("holdingRows")] public long HoldingRows { get; set; }
    [JsonProperty("holdingCompanyCount")] public int HoldingCompanyCount { get; set; }
    [JsonProperty("latestReportDate")] public string LatestReportDate { get; set; } = "";
    [JsonProperty("latestNavDate")] public string LatestNavDate { get; set; } = "";
    [JsonProperty("navSeriesFunds")] public int NavSeriesFunds { get; set; }
    [JsonProperty("navRows")] public long NavRows { get; set; }
}

/// <summary>基金列表项；数值列保留原始数值供 DataGrid 排序，显示列单独格式化。</summary>
public sealed class FundItem
{
    [JsonProperty("fundCode")] public string FundCode { get; set; } = "";
    [JsonProperty("shortName")] public string ShortName { get; set; } = "";
    [JsonProperty("fundTypeName")] public string FundTypeName { get; set; } = "";
    [JsonProperty("fundCompany")] public string FundCompany { get; set; } = "";
    [JsonProperty("manager")] public string Manager { get; set; } = "";
    [JsonProperty("nav")] public decimal? Nav { get; set; }
    [JsonProperty("navChgRt")] public decimal? NavChgRt { get; set; }
    [JsonProperty("navDate")] public string NavDate { get; set; } = "";
    [JsonProperty("endNav")] public decimal? EndNav { get; set; }
    [JsonProperty("return1M")] public decimal? Return1M { get; set; }
    [JsonProperty("return1Y")] public decimal? Return1Y { get; set; }
    [JsonProperty("return3Y")] public decimal? Return3Y { get; set; }
    [JsonProperty("holdingCompanyCount")] public int HoldingCompanyCount { get; set; }
    [JsonProperty("holdingValue")] public decimal? HoldingValue { get; set; }
    [JsonProperty("reportDate")] public string ReportDate { get; set; } = "";

    [JsonIgnore] public string NavText => Nav.HasValue ? Nav.Value.ToString("0.0000") : "--";
    [JsonIgnore] public string ChgText => NavChgRt.HasValue
        ? (NavChgRt.Value > 0 ? "+" : "") + NavChgRt.Value.ToString("0.00") + "%" : "--";
    [JsonIgnore] public string EndNavText => EndNav.HasValue ? (EndNav.Value / 100000000m).ToString("#,##0.00") + "亿" : "--";
    [JsonIgnore] public string ValueText => HoldingValue.HasValue
        ? (HoldingValue.Value / 100000000m).ToString("#,##0.00") + "亿" : "--";
    [JsonIgnore] public string Return1YText => Return1Y.HasValue
        ? (Return1Y.Value > 0 ? "+" : "") + Return1Y.Value.ToString("0.00") + "%" : "--";
}

/// <summary>基金列表响应。</summary>
public sealed class FundListResult
{
    [JsonProperty("stats")] public FundStats Stats { get; set; } = new();
    [JsonProperty("items")] public List<FundItem> Items { get; set; } = new();
    [JsonProperty("total")] public int Total { get; set; }
    [JsonProperty("page")] public int Page { get; set; }
    [JsonProperty("pageSize")] public int PageSize { get; set; }
    [JsonProperty("fundTypes")] public List<string> FundTypes { get; set; } = new();
    [JsonProperty("reportDates")] public List<string> ReportDates { get; set; } = new();
}

/// <summary>基金持股明细项（GET /api/fund/{code}/holdings）。</summary>
public sealed class FundHoldingItem
{
    [JsonProperty("companyId")] public string CompanyId { get; set; } = "";
    [JsonProperty("companyName")] public string CompanyName { get; set; } = "";
    [JsonProperty("exchange")] public string Exchange { get; set; } = "";
    [JsonProperty("industryEm")] public string IndustryEm { get; set; } = "";
    [JsonProperty("reportDate")] public string ReportDate { get; set; } = "";
    [JsonProperty("holdNum")] public decimal? HoldNum { get; set; }
    [JsonProperty("holdValue")] public decimal? HoldValue { get; set; }
    [JsonProperty("netvalueRatio")] public decimal? NetvalueRatio { get; set; }
    [JsonProperty("totalSharesRatio")] public decimal? TotalSharesRatio { get; set; }

    [JsonIgnore] public string HoldNumText => HoldNum.HasValue ? (HoldNum.Value / 10000m).ToString("#,##0.00") + "万股" : "--";
    [JsonIgnore] public string ValueText => HoldValue.HasValue ? (HoldValue.Value / 100000000m).ToString("#,##0.00") + "亿" : "--";
    [JsonIgnore] public string NetvalueRatioText => NetvalueRatio.HasValue ? NetvalueRatio.Value.ToString("0.00") + "%" : "--";
    [JsonIgnore] public string SharesRatioText => TotalSharesRatio.HasValue ? TotalSharesRatio.Value.ToString("0.0000") + "%" : "--";
}

/// <summary>单只基金持仓明细响应。</summary>
public sealed class FundHoldingsResult
{
    [JsonProperty("fundCode")] public string FundCode { get; set; } = "";
    [JsonProperty("fundName")] public string FundName { get; set; } = "";
    [JsonProperty("selectedReportDate")] public string SelectedReportDate { get; set; } = "";
    [JsonProperty("reportDates")] public List<string> ReportDates { get; set; } = new();
    [JsonProperty("companyCount")] public int CompanyCount { get; set; }
    [JsonProperty("totalHoldValue")] public decimal? TotalHoldValue { get; set; }
    [JsonProperty("items")] public List<FundHoldingItem> Items { get; set; } = new();
}

/// <summary>基金净值序列点。</summary>
public sealed class FundNavPoint
{
    [JsonProperty("navDate")] public string NavDate { get; set; } = "";
    [JsonProperty("unitNav")] public decimal? UnitNav { get; set; }
    [JsonProperty("accNav")] public decimal? AccNav { get; set; }
    [JsonProperty("navChgRt")] public decimal? NavChgRt { get; set; }

    [JsonIgnore] public string UnitNavText => UnitNav.HasValue ? UnitNav.Value.ToString("0.0000") : "--";
    [JsonIgnore] public string AccNavText => AccNav.HasValue ? AccNav.Value.ToString("0.0000") : "--";
    [JsonIgnore] public string ChgText => NavChgRt.HasValue
        ? (NavChgRt.Value > 0 ? "+" : "") + NavChgRt.Value.ToString("0.00") + "%" : "--";
}

/// <summary>基金档案详情（GET /api/fund/{code}）。</summary>
public sealed class FundDetail
{
    [JsonProperty("fundCode")] public string FundCode { get; set; } = "";
    [JsonProperty("shortName")] public string ShortName { get; set; } = "";
    [JsonProperty("fullName")] public string FullName { get; set; } = "";
    [JsonProperty("fundTypeName")] public string FundTypeName { get; set; } = "";
    [JsonProperty("fundCompany")] public string FundCompany { get; set; } = "";
    [JsonProperty("manager")] public string Manager { get; set; } = "";
    [JsonProperty("trustee")] public string Trustee { get; set; } = "";
    [JsonProperty("establishDate")] public string EstablishDate { get; set; } = "";
    [JsonProperty("endNav")] public decimal? EndNav { get; set; }
    [JsonProperty("endNavDate")] public string EndNavDate { get; set; } = "";
    [JsonProperty("nav")] public decimal? Nav { get; set; }
    [JsonProperty("navDate")] public string NavDate { get; set; } = "";
    [JsonProperty("benchmark")] public string Benchmark { get; set; } = "";
    [JsonProperty("riskLevel")] public string RiskLevel { get; set; } = "";
    [JsonProperty("return1M")] public decimal? Return1M { get; set; }
    [JsonProperty("return3M")] public decimal? Return3M { get; set; }
    [JsonProperty("return6M")] public decimal? Return6M { get; set; }
    [JsonProperty("return1Y")] public decimal? Return1Y { get; set; }
    [JsonProperty("return3Y")] public decimal? Return3Y { get; set; }
    [JsonProperty("returnThisYear")] public decimal? ReturnThisYear { get; set; }
    [JsonProperty("investTarget")] public string InvestTarget { get; set; } = "";
    [JsonProperty("holdingCompanyCount")] public int HoldingCompanyCount { get; set; }
    [JsonProperty("holdingValue")] public decimal? HoldingValue { get; set; }
    [JsonProperty("reportDates")] public List<string> ReportDates { get; set; } = new();

    [JsonIgnore] public string ProfileText =>
        "代码 " + FundCode + " · " + (string.IsNullOrEmpty(FundTypeName) ? "未分类" : FundTypeName) + "\n"
        + "全称 " + (string.IsNullOrEmpty(FullName) ? "--" : FullName) + "\n"
        + "基金公司 " + (string.IsNullOrEmpty(FundCompany) ? "--" : FundCompany)
        + " · 经理 " + (string.IsNullOrEmpty(Manager) ? "--" : Manager) + "\n"
        + "成立 " + (string.IsNullOrEmpty(EstablishDate) ? "--" : EstablishDate)
        + " · 规模 " + (EndNav.HasValue ? (EndNav.Value / 100000000m).ToString("#,##0.00") + " 亿" : "--") + "\n"
        + "近1月 " + Pct(Return1M) + " · 近1年 " + Pct(Return1Y) + " · 近3年 " + Pct(Return3Y);

    private static string Pct(decimal? value) => value.HasValue
        ? (value.Value > 0 ? "+" : "") + value.Value.ToString("0.00") + "%" : "--";
}

/// <summary>全市场逐日成交额/成交量聚合点（GET /api/market/turnover）。</summary>
public sealed class TurnoverPoint
{
    [JsonProperty("tradeDate")] public DateTime TradeDate { get; set; }
    [JsonProperty("dateText")] public string DateText { get; set; } = "";
    [JsonProperty("amount")] public decimal Amount { get; set; }
    [JsonProperty("volume")] public decimal Volume { get; set; }
    [JsonProperty("amountYi")] public decimal AmountYi { get; set; }
    [JsonProperty("volumeYiShou")] public decimal VolumeYiShou { get; set; }
    [JsonProperty("dataSource")] public string DataSource { get; set; } = "逐股历史汇总";
    [JsonProperty("hasVolume")] public bool HasVolume { get; set; } = true;
    [JsonProperty("companyCount")] public int CompanyCount { get; set; }
    [JsonProperty("amountChgPct")] public decimal? AmountChgPct { get; set; }
    [JsonProperty("volumeChgPct")] public decimal? VolumeChgPct { get; set; }
    [JsonProperty("amountMa5")] public decimal? AmountMa5 { get; set; }
    [JsonProperty("volumeMa5")] public decimal? VolumeMa5 { get; set; }
    [JsonProperty("avgPrice")] public decimal? AvgPrice { get; set; }
    [JsonProperty("avgPriceText")] public string AvgPriceText { get; set; } = "";
    [JsonProperty("amountText")] public string AmountText { get; set; } = "";
    [JsonProperty("volumeText")] public string VolumeText { get; set; } = "";
    [JsonProperty("amountChgText")] public string AmountChgText { get; set; } = "";
    [JsonProperty("volumeChgText")] public string VolumeChgText { get; set; } = "";
}

public sealed class TurnoverTrendResult
{
    [JsonProperty("items")] public List<TurnoverPoint> Items { get; set; } = new();
    [JsonProperty("days")] public int Days { get; set; }
    [JsonProperty("rowCount")] public int RowCount { get; set; }
    [JsonProperty("exchange")] public string Exchange { get; set; } = "";
    [JsonProperty("latestTradeDate")] public DateTime? LatestTradeDate { get; set; }
    [JsonProperty("latestAmountYi")] public decimal? LatestAmountYi { get; set; }
    [JsonProperty("latestVolumeYiShou")] public decimal? LatestVolumeYiShou { get; set; }
    [JsonProperty("averageAmountYi")] public decimal? AverageAmountYi { get; set; }
    [JsonProperty("peakAmountYi")] public decimal? PeakAmountYi { get; set; }
    [JsonProperty("peakAmountDate")] public string PeakAmountDate { get; set; } = "";
    [JsonProperty("troughAmountYi")] public decimal? TroughAmountYi { get; set; }
}

/// <summary>交易所官方每日 A 股总市值趋势点（GET /api/market/cap-trend）。</summary>
public sealed class MarketCapPoint
{
    [JsonProperty("tradeDate")] public DateTime TradeDate { get; set; }
    [JsonProperty("dateText")] public string DateText { get; set; } = "";
    [JsonProperty("totalCap")] public decimal TotalCap { get; set; }
    [JsonProperty("floatCap")] public decimal? FloatCap { get; set; }
    [JsonProperty("totalWanYi")] public decimal TotalWanYi { get; set; }
    [JsonProperty("floatWanYi")] public decimal? FloatWanYi { get; set; }
    [JsonProperty("totalYi")] public decimal TotalYi { get; set; }
    [JsonProperty("floatYi")] public decimal? FloatYi { get; set; }
    [JsonProperty("sseTotalWanYi")] public decimal? SseTotalWanYi { get; set; }
    [JsonProperty("szseTotalWanYi")] public decimal? SzseTotalWanYi { get; set; }
    [JsonProperty("listedCount")] public int? ListedCount { get; set; }
    [JsonProperty("avgPe")] public decimal? AvgPe { get; set; }
    [JsonProperty("totalChgPct")] public decimal? TotalChgPct { get; set; }
    [JsonProperty("totalMa5")] public decimal? TotalMa5 { get; set; }
    [JsonProperty("totalWanYiText")] public string TotalWanYiText { get; set; } = "";
    [JsonProperty("floatWanYiText")] public string FloatWanYiText { get; set; } = "";
    [JsonProperty("totalChgText")] public string TotalChgText { get; set; } = "";
    [JsonProperty("listedText")] public string ListedText { get; set; } = "";
    [JsonProperty("avgPeText")] public string AvgPeText { get; set; } = "";
}

public sealed class MarketCapTrendResult
{
    [JsonProperty("items")] public List<MarketCapPoint> Items { get; set; } = new();
    [JsonProperty("days")] public int Days { get; set; }
    [JsonProperty("rowCount")] public int RowCount { get; set; }
    [JsonProperty("exchange")] public string Exchange { get; set; } = "";
    [JsonProperty("latestTradeDate")] public DateTime? LatestTradeDate { get; set; }
    [JsonProperty("latestTotalWanYi")] public decimal? LatestTotalWanYi { get; set; }
    [JsonProperty("latestFloatWanYi")] public decimal? LatestFloatWanYi { get; set; }
    [JsonProperty("averageTotalWanYi")] public decimal? AverageTotalWanYi { get; set; }
    [JsonProperty("peakTotalWanYi")] public decimal? PeakTotalWanYi { get; set; }
    [JsonProperty("peakDate")] public string PeakDate { get; set; } = "";
    [JsonProperty("troughTotalWanYi")] public decimal? TroughTotalWanYi { get; set; }
    [JsonProperty("troughDate")] public string TroughDate { get; set; } = "";
    [JsonProperty("changePct")] public decimal? ChangePct { get; set; }
    [JsonProperty("latestListedCount")] public int? LatestListedCount { get; set; }
}
