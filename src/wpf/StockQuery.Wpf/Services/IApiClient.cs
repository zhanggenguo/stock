namespace StockQuery.Wpf.Services;

/// <summary>客户端与 .NET 10 API 的唯一数据入口。按 ADR-001，实现只允许 HTTP，不得直连数据库。</summary>
public interface IApiClient
{
    /// <summary>API 根地址，仅用于界面提示文案。</summary>
    string BaseUrl { get; }

    Task<Health> CheckHealthAsync(CancellationToken ct = default);
    Task<List<Company>> SearchAsync(string keyword, string exchange, int limit, string? industryId = null, CancellationToken ct = default);
    Task<List<IndustryNode>> GetIndustryTreeAsync(string scheme = "EM", CancellationToken ct = default);
    Task<Company> GetCompanyAsync(string companyId, CancellationToken ct = default);
    Task<List<MarketHistory>> GetMarketDailyAsync(string companyId, int limit = 500, CancellationToken ct = default);
    Task<List<InfoSource>> GetInfoSourcesAsync(CancellationToken ct = default);
    Task<InfoSource> CreateInfoSourceAsync(InfoSource item, CancellationToken ct = default);
    Task<InfoSource> UpdateInfoSourceAsync(long id, InfoSource item, CancellationToken ct = default);
    Task DeleteInfoSourceAsync(long id, CancellationToken ct = default);
    Task<Stats> GetStatsAsync(CancellationToken ct = default);
    Task<List<CompanyCollectionRun>> GetCompanyCollectionRunsAsync(CancellationToken ct = default);
    Task<List<MarketCollectionDay>> GetMarketCollectionDaysAsync(CancellationToken ct = default);
    Task<List<CollectionJob>> GetCollectionJobsAsync(string type, CancellationToken ct = default);
    Task StartCollectionAsync(string type, DateTime? startDate, DateTime? endDate, CancellationToken ct = default);
    Task<List<MigrationInfo>> GetMigrationsAsync(CancellationToken ct = default);
}

/// <summary>统一 API 异常，保留可读中文提示。</summary>
public sealed class ApiException : Exception
{
    public ApiException(string message, Exception? inner) : base(message, inner) { }
}
