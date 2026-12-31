namespace StockQuery.Wpf.Services;

/// <summary>客户端与 .NET 10 API 的唯一数据入口。按 ADR-001，实现只允许 HTTP，不得直连数据库。</summary>
public interface IApiClient
{
    /// <summary>API 根地址，仅用于界面提示文案。</summary>
    string BaseUrl { get; }

    Task<Health> CheckHealthAsync(CancellationToken ct = default);
    Task<List<Company>> SearchAsync(string keyword, string exchange, int limit, string? industryId = null, CancellationToken ct = default);
    Task<CompanyPage> SearchCompanyPageAsync(string keyword, string exchange, int page, int pageSize,
        string? industryId = null, CancellationToken ct = default);
    Task<List<IndustryNode>> GetIndustryTreeAsync(string scheme = "EM", CancellationToken ct = default);
    Task<Company> GetCompanyAsync(string companyId, CancellationToken ct = default);
    /// <summary>股东信息；reportDate 为空时取各表各自最新期，指定时只取该报告期。</summary>
    Task<ShareholderBundle?> GetShareholdersAsync(string companyId, string? reportDate = null, CancellationToken ct = default);
    Task<HolderPerspectiveResult> GetHolderPerspectiveAsync(string keyword, string holderType, string reportDate,
        int page, int pageSize, CancellationToken ct = default);
    /// <summary>股东持仓明细；reportDate 为空时按每公司每类最新期口径，指定时精确的该期持仓。</summary>
    Task<HolderHoldingsResult?> GetHolderHoldingsAsync(string holderKey, string? reportDate = null, CancellationToken ct = default);
    Task<List<MarketHistory>> GetMarketDailyAsync(string companyId, int limit = 500, CancellationToken ct = default);
    /// <summary>按交易日区间取全市场行情明细（股价统计页签用）。</summary>
    Task<List<MarketHistory>> GetMarketDailyRangeAsync(string? from, string? to, int limit, CancellationToken ct = default);
    /// <summary>指定交易日的市值统计卡；tradeDate 为空时 API 取最新交易日。</summary>
    Task<MarketStats> GetMarketStatsAsync(string? tradeDate = null, CancellationToken ct = default);
    Task<List<InfoSource>> GetInfoSourcesAsync(CancellationToken ct = default);
    Task<InfoSource> CreateInfoSourceAsync(InfoSource item, CancellationToken ct = default);
    Task<InfoSource> UpdateInfoSourceAsync(long id, InfoSource item, CancellationToken ct = default);
    Task DeleteInfoSourceAsync(long id, CancellationToken ct = default);
    Task<Stats> GetStatsAsync(CancellationToken ct = default);
    Task<List<CompanyCollectionRun>> GetCompanyCollectionRunsAsync(CancellationToken ct = default);
    Task<List<MarketCollectionDay>> GetMarketCollectionDaysAsync(CancellationToken ct = default);
    Task<List<CollectionJob>> GetCollectionJobsAsync(string type, CancellationToken ct = default);
    Task<CollectionDebugLog> GetCollectionDebugLogAsync(CancellationToken ct = default);
    Task<CollectionDebugLog> SetCollectionDebugLogAsync(bool enabled, CancellationToken ct = default);
    Task StartCollectionAsync(string type, DateTime? startDate, DateTime? endDate,
        double intervalSeconds, CancellationToken ct = default, string? source = null);
    /// <summary>基金列表（关键字/类型/报告期/分页）。</summary>
    Task<FundListResult> GetFundsAsync(string keyword, string fundType, string reportDate,
        int page, int pageSize, CancellationToken ct = default);
    /// <summary>基金档案；无该基金时返回 null。</summary>
    Task<FundDetail?> GetFundDetailAsync(string fundCode, CancellationToken ct = default);
    /// <summary>基金持股明细；reportDate 为空时取该基金最新报告期。</summary>
    Task<FundHoldingsResult?> GetFundHoldingsAsync(string fundCode, string? reportDate = null,
        CancellationToken ct = default);
    /// <summary>基金净值序列（按净值日期倒序）。</summary>
    Task<List<FundNavPoint>> GetFundNavAsync(string fundCode, int limit = 120, CancellationToken ct = default);
    /// <summary>全市场逐日成交额/成交量趋势，可指定日期区间与交易所。</summary>
    Task<TurnoverTrendResult> GetTurnoverTrendAsync(string? from = null, string? to = null,
        string? exchange = null, CancellationToken ct = default);
    /// <summary>交易所官方全市场总市值趋势，可指定日期区间与交易所。</summary>
    Task<MarketCapTrendResult> GetMarketCapTrendAsync(string? from = null, string? to = null,
        string? exchange = null, CancellationToken ct = default);
    Task<List<MigrationInfo>> GetMigrationsAsync(CancellationToken ct = default);
}

/// <summary>统一 API 异常，保留可读中文提示。</summary>
public sealed class ApiException : Exception
{
    public ApiException(string message, Exception? inner) : base(message, inner) { }
}
