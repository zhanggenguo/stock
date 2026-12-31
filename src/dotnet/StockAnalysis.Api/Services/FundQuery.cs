using System.Text.Json;
using Dapper;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;

namespace StockAnalysis.Api.Services;

/// <summary>
/// 基金维度查询：主档列表、档案、持股明细与净值序列。
/// 持仓汇总一律按「指定报告期」聚合；未指定时取该基金（或全库）最新报告期，
/// 与东财 jjcg 季报快照口径一致。
/// </summary>
public sealed class FundQuery(Db db)
{
    private const string FundColumns = """
        fund_code AS FundCode, short_name AS ShortName, full_name AS FullName,
        fund_type AS FundType, fund_type_name AS FundTypeName, bfund_type AS BFundType,
        derive_code AS DeriveCode, is_list_trade AS IsListTrade, establish_date AS EstablishDate,
        fund_company AS FundCompany, manager AS Manager, trustee AS Trustee, benchmark AS Benchmark,
        risk_level AS RiskLevel, end_nav AS EndNav, end_nav_date AS EndNavDate, net_nav AS NetNav,
        nav AS Nav, acc_nav AS AccNav, nav_chg_rt AS NavChgRt, nav_date AS NavDate,
        returns AS Returns, profile AS Profile, payload AS Payload, fetched_at AS FetchedAt
        """;

    public async Task<FundStats> StatsAsync(CancellationToken ct = default)
    {
        const string sql = """
            SELECT (SELECT COUNT(*) FROM fund) AS FundCount,
                   (SELECT COUNT(*) FROM fund WHERE profile IS NOT NULL) AS ProfileCount,
                   (SELECT COUNT(DISTINCT fund_code) FROM fund_holding) AS HoldingFundCount,
                   (SELECT COUNT(*) FROM fund_holding) AS HoldingRows,
                   (SELECT COUNT(DISTINCT company_id) FROM fund_holding) AS HoldingCompanyCount,
                   (SELECT COALESCE(MAX(report_date), '') FROM fund_holding) AS LatestReportDate,
                   (SELECT COALESCE(MAX(nav_date), '') FROM fund) AS LatestNavDate,
                   (SELECT COUNT(DISTINCT fund_code) FROM fund_nav_daily) AS NavSeriesFunds,
                   (SELECT COUNT(*) FROM fund_nav_daily) AS NavRows
            """;
        await using var conn = db.Open();
        return await conn.QuerySingleAsync<FundStats>(new CommandDefinition(sql, cancellationToken: ct));
    }

    public async Task<FundListResult> ListAsync(string? keyword, string? fundType, string? reportDate,
        int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 500);
        var key = (keyword ?? "").Trim();
        var type = (fundType ?? "").Trim();
        const string where = """
            WHERE (@Key = '' OR f.fund_code LIKE CONCAT('%', @Key, '%')
                   OR f.short_name LIKE CONCAT('%', @Key, '%')
                   OR f.fund_company LIKE CONCAT('%', @Key, '%')
                   OR f.manager LIKE CONCAT('%', @Key, '%'))
              AND (@Type = '' OR f.fund_type_name = @Type OR f.fund_type = @Type)
            """;
        var args = new DynamicParameters();
        args.Add("Key", key);
        args.Add("Type", type);
        args.Add("Limit", pageSize);
        args.Add("Offset", (page - 1) * pageSize);

        await using var conn = db.Open();
        var date = await ResolveReportDateAsync(conn, null, reportDate, ct);
        args.Add("ReportDate", date);

        var total = await conn.ExecuteScalarAsync<int>(
            new CommandDefinition("SELECT COUNT(*) FROM fund f " + where, args, cancellationToken: ct));
        var listArgs = new DynamicParameters();
        listArgs.Add("Key", key);
        listArgs.Add("Type", type);
        listArgs.Add("ReportDate", date);
        listArgs.Add("Limit", pageSize);
        listArgs.Add("Offset", (page - 1) * pageSize);
        var rows = (await conn.QueryAsync<FundListItem>($"""
            SELECT f.fund_code AS FundCode, COALESCE(f.short_name, '') AS ShortName,
                   COALESCE(f.fund_type_name, '其他') AS FundTypeName,
                   COALESCE(f.fund_company, '') AS FundCompany, COALESCE(f.manager, '') AS Manager,
                   f.nav AS Nav, f.nav_chg_rt AS NavChgRt, COALESCE(f.nav_date, '') AS NavDate,
                   f.end_nav AS EndNav, f.returns AS Returns,
                   COALESCE(h.cnt, 0) AS HoldingCompanyCount, h.val AS HoldingValue,
                   @ReportDate AS ReportDate
            FROM fund f
            LEFT JOIN (
              SELECT fund_code, COUNT(*) AS cnt, SUM(hold_value) AS val
              FROM fund_holding WHERE report_date = @ReportDate GROUP BY fund_code
            ) h ON h.fund_code = f.fund_code
            {where}
            ORDER BY h.val DESC, f.end_nav DESC, f.fund_code
            LIMIT @Limit OFFSET @Offset
            """, listArgs)).ToList();
        foreach (var row in rows)
        {
            row.Return1M = FundImport.ReturnOf(row.Returns, "SYL_Y");
            row.Return1Y = FundImport.ReturnOf(row.Returns, "SYL_1N");
            row.Return3Y = FundImport.ReturnOf(row.Returns, "SYL_3N");
        }

        var fundTypes = (await conn.QueryAsync<string>("""
            SELECT DISTINCT fund_type_name FROM fund WHERE fund_type_name IS NOT NULL ORDER BY fund_type_name
            """)).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        var reportDates = (await conn.QueryAsync<string>(
            "SELECT DISTINCT report_date FROM fund_holding ORDER BY report_date DESC")).ToList();

        return new FundListResult
        {
            Stats = await StatsAsync(ct),
            Items = rows,
            Total = total,
            Page = page,
            PageSize = pageSize,
            FundTypes = fundTypes,
            ReportDates = reportDates
        };
    }

    public async Task<FundDetail?> DetailAsync(string code, CancellationToken ct = default)
    {
        await using var conn = db.Open();
        var row = await conn.QuerySingleOrDefaultAsync<FundDetail>(
            new CommandDefinition($"SELECT {FundColumns} FROM fund WHERE fund_code = @Code",
                new { Code = code }, cancellationToken: ct));
        if (row is null) return null;

        ApplyReturns(row);
        ApplyProfile(row);
        var dates = (await conn.QueryAsync<string>(
            new CommandDefinition("SELECT DISTINCT report_date FROM fund_holding WHERE fund_code = @Code ORDER BY report_date DESC",
                new { Code = code }, cancellationToken: ct))).ToList();
        row.ReportDates = dates;
        row.LatestReportDate = dates.FirstOrDefault() ?? "";
        if (row.LatestReportDate.Length > 0)
        {
            var summary = await conn.QuerySingleOrDefaultAsync<HoldingSummary>(
                new CommandDefinition("""
                    SELECT COUNT(*) AS Cnt, SUM(hold_value) AS Val FROM fund_holding
                    WHERE fund_code = @Code AND report_date = @Date
                    """, new { Code = code, Date = row.LatestReportDate }, cancellationToken: ct));
            row.HoldingCompanyCount = summary?.Cnt ?? 0;
            row.HoldingValue = summary?.Val;
        }
        return row;
    }

    public async Task<FundHoldingsResult?> HoldingsAsync(string code, string? reportDate = null,
        CancellationToken ct = default)
    {
        await using var conn = db.Open();
        var dates = (await conn.QueryAsync<string>(
            new CommandDefinition("SELECT DISTINCT report_date FROM fund_holding WHERE fund_code = @Code ORDER BY report_date DESC",
                new { Code = code }, cancellationToken: ct))).ToList();
        if (dates.Count == 0)
        {
            var exists = await conn.ExecuteScalarAsync<int>(
                new CommandDefinition("SELECT COUNT(*) FROM fund WHERE fund_code = @Code",
                    new { Code = code }, cancellationToken: ct));
            return exists == 0 ? null : new FundHoldingsResult { FundCode = code, FundName = await FundNameAsync(conn, code, ct) };
        }
        var date = await ResolveReportDateAsync(conn, code, reportDate, ct);
        var items = (await conn.QueryAsync<FundHoldingItem>("""
            SELECT h.company_id AS CompanyId, COALESCE(c.name, '') AS CompanyName,
                   COALESCE(c.exchange, '') AS Exchange, COALESCE(c.industry_em, '') AS IndustryEm,
                   h.report_date AS ReportDate, h.hold_num AS HoldNum, h.hold_value AS HoldValue,
                   h.netvalue_ratio AS NetvalueRatio, h.total_shares_ratio AS TotalSharesRatio
            FROM fund_holding h LEFT JOIN company c ON c.company_id = h.company_id
            WHERE h.fund_code = @Code AND h.report_date = @Date
            ORDER BY h.hold_value DESC, h.company_id
            """, new { Code = code, Date = date })).ToList();

        return new FundHoldingsResult
        {
            FundCode = code,
            FundName = await FundNameAsync(conn, code, ct),
            SelectedReportDate = date,
            ReportDates = dates,
            CompanyCount = items.Count,
            TotalHoldValue = items.Sum(x => x.HoldValue ?? 0),
            Items = items
        };
    }

    public async Task<IReadOnlyList<FundNavPoint>> NavAsync(string code, int limit = 120, CancellationToken ct = default)
    {
        await using var conn = db.Open();
        return (await conn.QueryAsync<FundNavPoint>(new CommandDefinition("""
            SELECT nav_date AS NavDate, unit_nav AS UnitNav, acc_nav AS AccNav, nav_chg_rt AS NavChgRt
            FROM fund_nav_daily WHERE fund_code = @Code ORDER BY nav_date DESC LIMIT @Limit
            """, new { Code = code, Limit = Math.Clamp(limit, 1, 3000) }, cancellationToken: ct))).ToList();
    }

    public async Task<IReadOnlyList<FundHoldingItem>> CompanyFundHoldersAsync(string companyId,
        string? reportDate = null, CancellationToken ct = default)
    {
        await using var conn = db.Open();
        var date = await ResolveReportDateAsync(conn, null, reportDate, ct);
        return (await conn.QueryAsync<FundHoldingItem>("""
            SELECT h.fund_code AS CompanyId, COALESCE(h.fund_name, f.short_name, '') AS CompanyName,
                   COALESCE(f.fund_type_name, '') AS Exchange, '' AS IndustryEm,
                   h.report_date AS ReportDate, h.hold_num AS HoldNum, h.hold_value AS HoldValue,
                   h.netvalue_ratio AS NetvalueRatio, h.total_shares_ratio AS TotalSharesRatio
            FROM fund_holding h LEFT JOIN fund f ON f.fund_code = h.fund_code
            WHERE h.company_id = @CompanyId AND h.report_date = @Date
            ORDER BY h.hold_value DESC
            """, new { CompanyId = companyId, Date = date })).ToList();
    }

    private sealed class HoldingSummary
    {
        public int Cnt { get; set; }
        public decimal? Val { get; set; }
    }

    private static async Task<string> FundNameAsync(MySqlConnector.MySqlConnection conn, string code, CancellationToken ct)
    {
        return await conn.ExecuteScalarAsync<string>(
            new CommandDefinition("SELECT COALESCE(short_name, '') FROM fund WHERE fund_code = @Code",
                new { Code = code }, cancellationToken: ct)) ?? "";
    }

    /// <summary>指定报告期须在该范围实际存在，否则回退到最新期；空串表示全库最新期。</summary>
    private static async Task<string> ResolveReportDateAsync(MySqlConnector.MySqlConnection conn,
        string? fundCode, string? reportDate, CancellationToken ct)
    {
        var sql = string.IsNullOrWhiteSpace(fundCode)
            ? "SELECT COALESCE(MAX(report_date), '') FROM fund_holding"
            : "SELECT COALESCE(MAX(report_date), '') FROM fund_holding WHERE fund_code = @Code";
        var latest = await conn.ExecuteScalarAsync<string>(
            new CommandDefinition(sql, new { Code = fundCode }, cancellationToken: ct)) ?? "";
        var requested = (reportDate ?? "").Trim();
        if (requested.Length == 0) return latest;
        var exists = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            string.IsNullOrWhiteSpace(fundCode)
                ? "SELECT COUNT(*) FROM fund_holding WHERE report_date = @Date"
                : "SELECT COUNT(*) FROM fund_holding WHERE fund_code = @Code AND report_date = @Date",
            new { Code = fundCode, Date = requested }, cancellationToken: ct));
        return exists > 0 ? requested : latest;
    }

    private static void ApplyReturns(FundDetail row)
    {
        row.Return1M = FundImport.ReturnOf(row.Returns, "SYL_Y");
        row.Return3M = FundImport.ReturnOf(row.Returns, "SYL_3Y");
        row.Return6M = FundImport.ReturnOf(row.Returns, "SYL_6Y");
        row.Return1Y = FundImport.ReturnOf(row.Returns, "SYL_1N");
        row.Return3Y = FundImport.ReturnOf(row.Returns, "SYL_3N");
        row.ReturnThisYear = FundImport.ReturnOf(row.Returns, "SYL_JN");
    }

    private static void ApplyProfile(FundDetail row)
    {
        if (string.IsNullOrWhiteSpace(row.Profile)) return;
        try
        {
            using var doc = JsonDocument.Parse(row.Profile);
            var e = doc.RootElement;
            row.InvestTarget = Str(e, "INVTGT");
            row.InvestStrategy = Str(e, "INVSTRA");
        }
        catch (JsonException) { }
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
