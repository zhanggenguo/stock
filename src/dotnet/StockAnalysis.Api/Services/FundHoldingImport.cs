using System.Globalization;
using System.Text.Json;
using Dapper;
using StockAnalysis.Api.Data;

namespace StockAnalysis.Api.Services;

public sealed record FundHoldingImportResult(int Scanned, long Rows, int Failed, List<string> Errors);

/// <summary>
/// 把 company_shareholder 中 jjcg（基金持股）的 payload 规范化成 fund_holding。
///
/// 设计取舍：东财没有提供可批量拉取的「基金全部持仓」接口，而公司 F10 的 jjcg 已经按报告期
/// 给出了基金代码、持股数、持仓市值、占净值比例，因此直接规范化这 8 万余行即可获得基金维度的
/// 持仓事实，无需对 8021 只基金逐个请求。代价是口径为「每家公司前 50 名基金股东」，
/// 属于可见持仓的下界，界面需明确标注。
///
/// 幂等粒度 (fund_code, company_id, report_date)，重复执行只覆盖，不新增。
/// </summary>
public sealed class FundHoldingImport(Db db, ILogger<FundHoldingImport> logger)
{
    private const int BatchSize = 500;
    private const decimal RatioLimit = 999999.999999m;

    public async Task<FundHoldingImportResult> ImportAsync(CancellationToken ct = default)
    {
        var errors = new List<string>();
        var scanned = 0;
        long rows = 0;
        var failed = 0;
        long lastId = 0;

        await using var conn = db.Open();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var batch = (await conn.QueryAsync<SourceRow>("""
                SELECT id AS Id, company_id AS CompanyId, holder_name AS HolderName,
                       report_date AS ReportDate, payload AS Payload, fetched_at AS FetchedAt
                FROM company_shareholder
                WHERE category = 'jjcg' AND id > @LastId
                ORDER BY id LIMIT @Take
                """, new { LastId = lastId, Take = BatchSize })).ToList();
            if (batch.Count == 0) break;
            lastId = batch[^1].Id;
            scanned += batch.Count;

            var mapped = new List<HoldingRow>();
            foreach (var source in batch)
            {
                try
                {
                    var row = Map(source);
                    if (row is not null) mapped.Add(row);
                }
                catch (Exception ex)
                {
                    failed++;
                    if (errors.Count < 20) errors.Add($"id={source.Id}: {ex.Message}");
                }
            }
            if (mapped.Count == 0) continue;

            try
            {
                await UpsertAsync(conn, mapped, ct);
                await EnsureFundsAsync(conn, mapped, ct);
                rows += mapped.Count;
            }
            catch (Exception ex)
            {
                failed += mapped.Count;
                if (errors.Count < 20) errors.Add($"批次 id>{lastId - BatchSize}: {ex.Message}");
                logger.LogError(ex, "基金持仓批次写入失败");
            }
        }

        return new FundHoldingImportResult(scanned, rows, failed, errors);
    }

    private sealed class SourceRow
    {
        public long Id { get; set; }
        public string CompanyId { get; set; } = "";
        public string? HolderName { get; set; }
        public string? ReportDate { get; set; }
        public string? Payload { get; set; }
        public string FetchedAt { get; set; } = "";
    }

    private sealed class HoldingRow
    {
        public string FundCode = "";
        public string? FundName;
        public string CompanyId = "";
        public string ReportDate = "";
        public string? OrgType;
        public string? DeriveCode;
        public decimal? HoldNum;
        public decimal? HoldValue;
        public decimal? NetvalueRatio;
        public decimal? TotalSharesRatio;
        public decimal? FreeSharesRatio;
        public decimal? FreeMarketCap;
        public string? Payload;
        public string FetchedAt = "";
    }

    private static HoldingRow? Map(SourceRow source)
    {
        if (string.IsNullOrWhiteSpace(source.Payload)) return null;
        using var doc = JsonDocument.Parse(source.Payload);
        var e = doc.RootElement;
        if (e.ValueKind != JsonValueKind.Object) return null;

        var code = GetString(e, "FUND_CODE") ?? GetString(e, "HOLDER_CODE");
        if (string.IsNullOrWhiteSpace(code)) return null;
        var reportDate = source.ReportDate;
        if (string.IsNullOrWhiteSpace(reportDate))
        {
            var raw = GetString(e, "REPORT_DATE");
            if (raw is { Length: >= 10 }) reportDate = raw[..10];
        }
        if (string.IsNullOrWhiteSpace(reportDate)) return null;

        return new HoldingRow
        {
            FundCode = code.Trim(),
            FundName = GetString(e, "HOLDER_NAME") ?? source.HolderName,
            CompanyId = source.CompanyId,
            ReportDate = reportDate,
            OrgType = GetString(e, "ORG_TYPE"),
            DeriveCode = GetString(e, "FUND_DERIVECODE"),
            HoldNum = GetDecimal(e, "TOTAL_SHARES") ?? GetDecimal(e, "FREE_SHARES"),
            HoldValue = GetDecimal(e, "HOLD_VALUE"),
            NetvalueRatio = SafeRatio(GetDecimal(e, "NETVALUE_RATIO")),
            TotalSharesRatio = SafeRatio(GetDecimal(e, "TOTALSHARES_RATIO")),
            FreeSharesRatio = SafeRatio(GetDecimal(e, "FREESHARES_RATIO")),
            FreeMarketCap = GetDecimal(e, "FREE_MARKET_CAP"),
            Payload = source.Payload,
            FetchedAt = source.FetchedAt
        };
    }

    private static async Task UpsertAsync(MySqlConnector.MySqlConnection conn, List<HoldingRow> rows, CancellationToken ct)
    {
        var columns = "(fund_code, fund_name, company_id, report_date, org_type, derive_code, hold_num, hold_value, "
                    + "netvalue_ratio, total_shares_ratio, free_shares_ratio, free_market_cap, payload, fetched_at)";
        var values = rows.Select((_, i) =>
            $"(@FundCode{i}, @FundName{i}, @CompanyId{i}, @ReportDate{i}, @OrgType{i}, @DeriveCode{i}, "
            + $"@HoldNum{i}, @HoldValue{i}, @NetvalueRatio{i}, @TotalSharesRatio{i}, @FreeSharesRatio{i}, "
            + $"@FreeMarketCap{i}, @Payload{i}, @FetchedAt{i})");
        var sql = $"INSERT INTO fund_holding {columns} VALUES " + string.Join(",\n", values) + """
             ON DUPLICATE KEY UPDATE
               fund_name = VALUES(fund_name), org_type = VALUES(org_type), derive_code = VALUES(derive_code),
               hold_num = VALUES(hold_num), hold_value = VALUES(hold_value),
               netvalue_ratio = VALUES(netvalue_ratio), total_shares_ratio = VALUES(total_shares_ratio),
               free_shares_ratio = VALUES(free_shares_ratio), free_market_cap = VALUES(free_market_cap),
               payload = VALUES(payload), fetched_at = VALUES(fetched_at)
            """;
        var p = new DynamicParameters();
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            p.Add($"FundCode{i}", r.FundCode);
            p.Add($"FundName{i}", r.FundName);
            p.Add($"CompanyId{i}", r.CompanyId);
            p.Add($"ReportDate{i}", r.ReportDate);
            p.Add($"OrgType{i}", r.OrgType);
            p.Add($"DeriveCode{i}", r.DeriveCode);
            p.Add($"HoldNum{i}", r.HoldNum);
            p.Add($"HoldValue{i}", r.HoldValue);
            p.Add($"NetvalueRatio{i}", r.NetvalueRatio);
            p.Add($"TotalSharesRatio{i}", r.TotalSharesRatio);
            p.Add($"FreeSharesRatio{i}", r.FreeSharesRatio);
            p.Add($"FreeMarketCap{i}", r.FreeMarketCap);
            p.Add($"Payload{i}", r.Payload);
            p.Add($"FetchedAt{i}", r.FetchedAt);
        }
        await conn.ExecuteAsync(new CommandDefinition(sql, p, cancellationToken: ct));
    }

    /// <summary>确保每只出现过的基金在 fund 主档里至少有一行（代码与名称），档案采集后再补全字段。</summary>
    private static async Task EnsureFundsAsync(MySqlConnector.MySqlConnection conn, List<HoldingRow> rows, CancellationToken ct)
    {
        var funds = rows.GroupBy(r => r.FundCode, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First()).ToList();
        var values = funds.Select((_, i) => $"(@Code{i}, @Name{i}, @Derive{i}, @Fetched{i})");
        var sql = "INSERT INTO fund (fund_code, short_name, derive_code, fetched_at) VALUES "
            + string.Join(",\n", values)
            + " ON DUPLICATE KEY UPDATE fund_code = fund_code";
        var p = new DynamicParameters();
        for (var i = 0; i < funds.Count; i++)
        {
            p.Add($"Code{i}", funds[i].FundCode);
            p.Add($"Name{i}", funds[i].FundName);
            p.Add($"Derive{i}", funds[i].DeriveCode);
            p.Add($"Fetched{i}", funds[i].FetchedAt);
        }
        await conn.ExecuteAsync(new CommandDefinition(sql, p, cancellationToken: ct));
    }

    private static decimal? SafeRatio(decimal? value) =>
        value.HasValue && value.Value >= -RatioLimit && value.Value <= RatioLimit ? value : null;

    private static string? GetString(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static decimal? GetDecimal(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number) return v.TryGetDecimal(out var d) ? d : null;
        if (v.ValueKind == JsonValueKind.String && decimal.TryParse(v.GetString(), NumberStyles.Any,
                CultureInfo.InvariantCulture, out var s)) return s;
        return null;
    }
}
