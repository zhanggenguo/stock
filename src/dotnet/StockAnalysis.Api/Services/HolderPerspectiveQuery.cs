using System.Text;
using System.Text.Json.Serialization;
using Dapper;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;

namespace StockAnalysis.Api.Services;

/// <summary>
/// 股东透视：以股东为主体，反查其投资了哪些企业、持股比例与估算市值。
/// 口径：
/// - 股东范围仅 sdgd(十大股东) + sdltgd(十大流通股东)，每家公司每类只取最新报告期；
/// - 股东名做全半角/空白归一化后聚合，避免同一股东被拆成多条；
/// - 估算市值 = 最新交易日总市值 × 持股比例 ÷ 100，属时点错配的估算值；
/// - 同一股东在同一家公司的 sdgd/sdltgd 重复持仓只计一次市值（优先 sdgd 口径），明细保留两类供查看。
/// </summary>
public sealed class HolderPerspectiveQuery(Db db)
{
    // 持仓数据只在公司导入时变化，缓存 3 分钟；兼顾性能与数据新鲜度。
    // _cache 为全量多期持仓（供历史期下钻），_latestCache 为每公司每类最新期的口径视图（供股东列表与默认明细）。
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(3);
    private static readonly object CacheLock = new();
    private static List<Position>? _cache;
    private static List<Position>? _latestCache;
    private static DateTime _cacheAt;

    private sealed class RawRow
    {
        public string CompanyId { get; set; } = "";
        public string Category { get; set; } = "";
        public string? ReportDate { get; set; }
        public string? HolderName { get; set; }
        public string? HolderType { get; set; }
        public int? HolderRank { get; set; }
        public decimal? HoldNum { get; set; }
        public decimal? HoldNumRatio { get; set; }
        public decimal? ChangeRatio { get; set; }
        public string? CompanyName { get; set; }
        public string? Exchange { get; set; }
        public string? IndustryEm { get; set; }
    }

    private sealed class MarketRow
    {
        public string CompanyId { get; set; } = "";
        public DateTime TradeDate { get; set; }
        public decimal TotalMarketCap { get; set; }
    }

    private sealed class Position
    {
        public string HolderKey { get; set; } = "";
        public HolderHoldingItem Item { get; set; } = new();
    }

    public async Task<HolderPerspectiveResult> ListAsync(
        string? keyword, string? holderType, string? reportDate, int page, int pageSize)
    {
        var positions = await LoadPositionsAsync();
        var byHolder = new Dictionary<string, List<Position>>(StringComparer.Ordinal);
        foreach (var p in positions)
        {
            if (!byHolder.TryGetValue(p.HolderKey, out var list))
                byHolder[p.HolderKey] = list = new List<Position>();
            list.Add(p);
        }

        var allItems = new List<HolderPerspectiveItem>();
        var companyIdsAll = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, g) in byHolder)
        {
            var perCompany = g
                .GroupBy(p => p.Item.CompanyId)
                .Select(cg => cg.OrderBy(p => p.Item.Category == "sdgd" ? 0 : 1).First())
                .ToList();
            var valued = perCompany.Where(p => p.Item.EstimatedValue.HasValue).ToList();
            var dates = g.Select(p => p.Item.ReportDate)
                .Where(d => !string.IsNullOrEmpty(d)).OrderByDescending(d => d).ToList();
            var item = new HolderPerspectiveItem
            {
                HolderKey = key,
                HolderName = g.Select(p => p.Item.HolderName).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? key,
                HolderType = g.Select(p => p.Item.HolderTypeText).FirstOrDefault(t => !string.IsNullOrEmpty(t)) ?? "",
                CompanyCount = perCompany.Count,
                TotalValue = valued.Count > 0 ? valued.Sum(p => p.Item.EstimatedValue!.Value) : null,
                MissingMarketCount = perCompany.Count - valued.Count,
                ReportDate = dates.FirstOrDefault() ?? ""
            };
            item.CompanyIds = perCompany.Select(p => p.Item.CompanyId).ToList();
            allItems.Add(item);
            foreach (var p in perCompany) companyIdsAll.Add(p.Item.CompanyId);
        }

        var kw = (keyword ?? "").Trim();
        var filtered = allItems.Where(x =>
            (string.IsNullOrEmpty(holderType) || x.HolderType == holderType) &&
            (string.IsNullOrEmpty(reportDate) || x.ReportDate == reportDate) &&
            (string.IsNullOrEmpty(kw) ||
             x.HolderName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
             x.HolderKey.Contains(kw, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(x => x.TotalValue ?? decimal.MinValue)
            .ThenByDescending(x => x.CompanyCount)
            .ThenBy(x => x.HolderName)
            .ToList();

        var marketDate = positions.Select(p => p.Item.TradeDate)
            .Where(d => !string.IsNullOrEmpty(d)).OrderByDescending(d => d).FirstOrDefault() ?? "";
        var companyIds = filtered.SelectMany(x => x.CompanyIds).Distinct().Count();
        var totalValue = filtered.Where(x => x.TotalValue.HasValue).Sum(x => x.TotalValue!.Value);
        var reportDates = filtered.Select(x => x.ReportDate).Where(d => !string.IsNullOrEmpty(d))
            .Distinct().OrderByDescending(d => d).ToList();

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var types = allItems.Select(x => x.HolderType).Where(t => !string.IsNullOrEmpty(t))
            .Distinct().OrderBy(t => t).ToList();

        return new HolderPerspectiveResult
        {
            Stats = new HolderPerspectiveStats
            {
                HolderCount = filtered.Count,
                CompanyCount = companyIds,
                TotalValue = totalValue > 0 ? totalValue : null,
                ReportDate = reportDates.FirstOrDefault() ?? "",
                MarketTradeDate = marketDate
            },
            Items = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            Total = filtered.Count,
            Page = page,
            PageSize = pageSize,
            HolderTypes = types
        };
    }

    public async Task<HolderHoldingsResult?> GetHoldingsAsync(string holderKey, string? reportDate = null)
    {
        if (string.IsNullOrEmpty(holderKey)) return null;
        var key = Normalize(holderKey);
        // 指定报告期时从全量多期持仓里精确取该期；默认仍按每公司每类最新期的口径。
        var all = await LoadPositionsAsync(latestOnly: false);
        var reportDates = all.Where(p => p.HolderKey == key)
            .Select(p => p.Item.ReportDate).Where(d => !string.IsNullOrEmpty(d))
            .Distinct().OrderByDescending(d => d).ToList();
        var positions = string.IsNullOrEmpty(reportDate)
            ? await LoadPositionsAsync()
            : all;
        var rows = positions.Where(p => p.HolderKey == key).ToList();
        if (rows.Count == 0) return null;
        if (!string.IsNullOrEmpty(reportDate))
            rows = rows.Where(p => p.Item.ReportDate == reportDate).ToList();

        var items = rows
            .OrderByDescending(p => p.Item.EstimatedValue ?? decimal.MinValue)
            .ThenBy(p => p.Item.CompanyId)
            .Select(p => p.Item)
            .ToList();

        var perCompany = rows.GroupBy(p => p.Item.CompanyId)
            .Select(cg => cg.OrderBy(p => p.Item.Category == "sdgd" ? 0 : 1).First()).ToList();
        var valued = perCompany.Where(p => p.Item.EstimatedValue.HasValue).Sum(p => p.Item.EstimatedValue!.Value);
        var sample = all.First(p => p.HolderKey == key).Item;
        return new HolderHoldingsResult
        {
            ReportDates = reportDates,
            HolderKey = key,
            HolderName = sample.HolderName,
            HolderType = sample.HolderTypeText,
            CompanyCount = perCompany.Count,
            TotalValue = valued > 0 ? valued : null,
            ReportDate = rows.Select(p => p.Item.ReportDate).Where(d => !string.IsNullOrEmpty(d))
                .OrderByDescending(d => d).FirstOrDefault() ?? "",
            MarketTradeDate = rows.Select(p => p.Item.TradeDate).Where(d => !string.IsNullOrEmpty(d))
                .OrderByDescending(d => d).FirstOrDefault() ?? "",
            Items = items
        };
    }

    private async Task<List<Position>> LoadPositionsAsync(bool latestOnly = true)
    {
        lock (CacheLock)
        {
            if (_cache is not null && _latestCache is not null && DateTime.UtcNow - _cacheAt < CacheTtl)
                return latestOnly ? _latestCache : _cache;
        }
        var loaded = await LoadPositionsFromDbAsync();
        var latest = LatestPeriods(loaded);
        lock (CacheLock)
        {
            _cache = loaded;
            _latestCache = latest;
            _cacheAt = DateTime.UtcNow;
        }
        return latestOnly ? latest : loaded;
    }

    /// <summary>每家公司每类只保留最新报告期，兑现文档口径；补导历史期后不会重复计算市值。</summary>
    private static List<Position> LatestPeriods(List<Position> all)
    {
        var maxDate = new Dictionary<(string CompanyId, string Category), string>();
        foreach (var p in all)
        {
            var key = (p.Item.CompanyId, p.Item.Category);
            var date = p.Item.ReportDate ?? "";
            if (!maxDate.TryGetValue(key, out var current) || string.CompareOrdinal(date, current) > 0)
                maxDate[key] = date;
        }
        return all.Where(p => maxDate[(p.Item.CompanyId, p.Item.Category)] == (p.Item.ReportDate ?? "")).ToList();
    }

    private async Task<List<Position>> LoadPositionsFromDbAsync()
    {
        await using var conn = db.Open();

        const string sql = """
            SELECT s.company_id AS CompanyId, s.category AS Category, s.report_date AS ReportDate,
                   s.holder_name AS HolderName, s.holder_type AS HolderType, s.holder_rank AS HolderRank,
                   s.hold_num AS HoldNum, s.hold_num_ratio AS HoldNumRatio, s.change_ratio AS ChangeRatio,
                   c.name AS CompanyName, c.exchange AS Exchange, c.industry_em AS IndustryEm
            FROM company_shareholder s
            LEFT JOIN company c ON c.company_id = s.company_id
            WHERE s.category IN ('sdgd','sdltgd') AND s.holder_name IS NOT NULL AND s.holder_name <> ''
            """;
        var raw = (await conn.QueryAsync<RawRow>(sql)).ToList();
        if (raw.Count == 0) return [];

        const string marketSql = """
            SELECT m.company_id AS CompanyId, m.trade_date AS TradeDate, m.total_market_cap AS TotalMarketCap
            FROM fact_market_cap_daily m
            JOIN (SELECT company_id, MAX(trade_date) AS md FROM fact_market_cap_daily GROUP BY company_id) t
              ON t.company_id = m.company_id AND t.md = m.trade_date
            """;
        var markets = (await conn.QueryAsync<MarketRow>(marketSql))
            .ToDictionary(m => m.CompanyId, m => m);

        var result = new List<Position>(raw.Count);
        foreach (var r in raw)
        {
            var key = Normalize(r.HolderName);
            if (key.Length == 0) continue;
            markets.TryGetValue(r.CompanyId, out var market);
            var ratio = r.HoldNumRatio;
            decimal? estimated = ratio.HasValue && market is not null
                ? market.TotalMarketCap * ratio.Value / 100m
                : null;
            result.Add(new Position
            {
                HolderKey = key,
                Item = new HolderHoldingItem
                {
                    CompanyId = r.CompanyId,
                    CompanyName = r.CompanyName ?? "",
                    Exchange = r.Exchange ?? "",
                    IndustryEm = r.IndustryEm ?? "",
                    Category = r.Category,
                    ReportDate = r.ReportDate ?? "",
                    HolderRank = r.HolderRank,
                    HoldNum = r.HoldNum,
                    Ratio = ratio,
                    MarketCap = market?.TotalMarketCap,
                    EstimatedValue = estimated,
                    TradeDate = market?.TradeDate.ToString("yyyy-MM-dd"),
                    ChangeRatio = r.ChangeRatio,
                    HolderName = r.HolderName ?? "",
                    HolderTypeText = string.IsNullOrWhiteSpace(r.HolderType) ? "未标注" : r.HolderType.Trim()
                }
            });
        }
        return result;
    }

    /// <summary>全角转半角 + 去除所有空白，让同一股东的不同写法归并到同一 key。</summary>
    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            if (char.IsWhiteSpace(c)) continue;
            var code = c;
            if (code is >= '！' and <= '～') code = (char)(code - 0xFEE0);
            else if (code == '　') continue;
            sb.Append(code);
        }
        return sb.ToString();
    }
}
