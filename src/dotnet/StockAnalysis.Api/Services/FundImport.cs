using System.Globalization;
using System.Text.Json;
using Dapper;
using MySqlConnector;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;

namespace StockAnalysis.Api.Services;

public sealed record FundImportResult(int Files, int FundRows, long NavRows, int Failed, List<string> Errors);

/// <summary>
/// 读取 phase3 采集脚本落盘的原始 JSON（data/raw/funds/*.json），幂等 UPSERT 到
/// fund 与 fund_nav_daily。采集脚本只落原始数据，所有清洗与写库都在这里完成。
///
/// 文件信封：{ "kind": "rank|info|detail|nav", "source", "url", "fetched_at", "fund_code"?, "data": 原始响应 }
/// 主档采用 COALESCE(VALUES(col), fund.col) 增量补全：三类来源字段互补，
/// 后写入的文件不会因为某字段为空而抹掉先前采集到的值。
/// </summary>
public sealed class FundImport(Db db, ILogger<FundImport> logger)
{
    private static readonly Dictionary<string, string> TypeNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["001"] = "股票型", ["002"] = "混合型", ["003"] = "债券型", ["004"] = "指数型",
        ["005"] = "QDII", ["006"] = "货币型", ["007"] = "FOF", ["008"] = "混合债券型",
        ["009"] = "定开债券", ["010"] = "其他", ["011"] = "ETF联接", ["1"] = "股票型",
        ["2"] = "混合型", ["3"] = "债券型", ["4"] = "指数型", ["5"] = "QDII", ["6"] = "货币型"
    };

    public async Task<FundImportResult> ImportAsync(string directory, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var files = 0;
        var fundRows = 0;
        long navRows = 0;
        var failed = 0;

        if (!Directory.Exists(directory))
            return new FundImportResult(0, 0, 0, 0, ["找不到基金采集目录：" + directory]);

        await using var conn = db.Open();
        foreach (var file in Directory.EnumerateFiles(directory, "*.json")
                     .Where(f => !string.Equals(Path.GetFileName(f), "fetch_log.json", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(f => f, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            files++;
            try
            {
                using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(file, ct));
                var root = doc.RootElement;
                var kind = Str(root, "kind");
                var fetchedAt = Str(root, "fetched_at") ?? DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz");
                if (!root.TryGetProperty("data", out var data))
                    throw new InvalidOperationException("缺少 data 节点");
                var datas = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("Datas", out var ds)
                    ? ds : default;

                switch (kind)
                {
                    case "rank":
                        fundRows += await UpsertFundsAsync(conn, RankRows(datas, fetchedAt), ct);
                        break;
                    case "info":
                        fundRows += await UpsertFundsAsync(conn, InfoRows(datas, fetchedAt), ct);
                        break;
                    case "detail":
                        // 东财对部分机构/理财代码返回 Datas: null + TotalCount: 0（明确"无此基金档案"），
                        // 属于正常的空结果，跳过即可，不能当成导入失败。
                        if (datas.ValueKind != JsonValueKind.Object)
                        {
                            logger.LogDebug("基金档案为空，跳过：{File}", Path.GetFileName(file));
                            break;
                        }
                        fundRows += await UpsertFundsAsync(conn, [DetailRow(datas, fetchedAt)], ct);
                        break;
                    case "nav":
                        var code = Str(root, "fund_code") ?? "";
                        if (code.Length == 0) throw new InvalidOperationException("nav 文件缺少 fund_code");
                        navRows += await UpsertNavsAsync(conn, code, datas, fetchedAt, ct);
                        break;
                    default:
                        throw new InvalidOperationException("未知 kind：" + kind);
                }
            }
            catch (Exception ex)
            {
                failed++;
                if (errors.Count < 20) errors.Add(Path.GetFileName(file) + ": " + ex.Message);
                logger.LogError(ex, "基金原始文件导入失败：{File}", file);
            }
        }

        return new FundImportResult(files, fundRows, navRows, failed, errors);
    }

    private static List<Fund> RankRows(JsonElement datas, string fetchedAt)
    {
        var list = new List<Fund>();
        if (datas.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in datas.EnumerateArray())
        {
            var code = Str(e, "FCODE");
            if (string.IsNullOrWhiteSpace(code)) continue;
            var type = Str(e, "FUNDTYPE");
            list.Add(new Fund
            {
                FundCode = code,
                ShortName = Str(e, "SHORTNAME"),
                FundType = type,
                FundTypeName = type is not null && TypeNames.TryGetValue(type, out var name) ? name : "其他",
                BFundType = Str(e, "BFUNDTYPE"),
                IsListTrade = Str(e, "ISLISTTRADE"),
                EndNav = Num(e, "ENDNAV"),
                Nav = Num(e, "DWJZ"),
                AccNav = Num(e, "LJJZ"),
                NavChgRt = Num(e, "RZDF"),
                NavDate = Date(Str(e, "FSRQ")),
                Returns = ReturnsJson(e),
                Payload = e.GetRawText(),
                FetchedAt = fetchedAt
            });
        }
        return list;
    }

    private static List<Fund> InfoRows(JsonElement datas, string fetchedAt)
    {
        var list = new List<Fund>();
        if (datas.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in datas.EnumerateArray())
        {
            var code = Str(e, "FCODE");
            if (string.IsNullOrWhiteSpace(code)) continue;
            list.Add(new Fund
            {
                FundCode = code,
                ShortName = Str(e, "SHORTNAME"),
                Nav = Num(e, "NAV"),
                AccNav = Num(e, "ACCNAV"),
                NavChgRt = Num(e, "NAVCHGRT"),
                NavDate = Date(Str(e, "PDATE")),
                Payload = e.GetRawText(),
                FetchedAt = fetchedAt
            });
        }
        return list;
    }

    private static Fund DetailRow(JsonElement datas, string fetchedAt)
    {
        if (datas.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("detail 的 Datas 不是对象");
        var code = Str(datas, "FCODE") ?? throw new InvalidOperationException("detail 缺少 FCODE");
        var typeName = Str(datas, "FTYPE");
        return new Fund
        {
            FundCode = code,
            ShortName = Str(datas, "SHORTNAME"),
            FullName = Str(datas, "FULLNAME"),
            FundTypeName = Clean(typeName),
            DeriveCode = null,
            EstablishDate = Date(Str(datas, "ESTABDATE")),
            FundCompany = Clean(Str(datas, "JJGS")),
            Manager = Clean(Str(datas, "JJJL")),
            Trustee = Clean(Str(datas, "TGYH")),
            Benchmark = Clean(Str(datas, "BENCH") ?? Str(datas, "PERFCMP")),
            RiskLevel = Clean(Str(datas, "RLEVEL_SZ") ?? Str(datas, "RISKLEVEL")),
            EndNav = Num(datas, "ENDNAV"),
            EndNavDate = Date(Str(datas, "FEGMRQ")),
            NetNav = Num(datas, "NETNAV"),
            Profile = datas.GetRawText(),
            FetchedAt = fetchedAt
        };
    }

    private async Task<int> UpsertFundsAsync(MySqlConnection conn, List<Fund> rows, CancellationToken ct)
    {
        if (rows.Count == 0) return 0;
        const string columns = """
            (fund_code, short_name, full_name, fund_type, fund_type_name, bfund_type, derive_code,
             is_list_trade, establish_date, fund_company, manager, trustee, benchmark, risk_level,
             end_nav, end_nav_date, net_nav, nav, acc_nav, nav_chg_rt, nav_date, returns, profile, payload, fetched_at)
            """;
        const string update = """
             ON DUPLICATE KEY UPDATE
               short_name = COALESCE(VALUES(short_name), fund.short_name),
               full_name = COALESCE(VALUES(full_name), fund.full_name),
               fund_type = COALESCE(VALUES(fund_type), fund.fund_type),
               fund_type_name = COALESCE(VALUES(fund_type_name), fund.fund_type_name),
               bfund_type = COALESCE(VALUES(bfund_type), fund.bfund_type),
               derive_code = COALESCE(VALUES(derive_code), fund.derive_code),
               is_list_trade = COALESCE(VALUES(is_list_trade), fund.is_list_trade),
               establish_date = COALESCE(VALUES(establish_date), fund.establish_date),
               fund_company = COALESCE(VALUES(fund_company), fund.fund_company),
               manager = COALESCE(VALUES(manager), fund.manager),
               trustee = COALESCE(VALUES(trustee), fund.trustee),
               benchmark = COALESCE(VALUES(benchmark), fund.benchmark),
               risk_level = COALESCE(VALUES(risk_level), fund.risk_level),
               end_nav = COALESCE(VALUES(end_nav), fund.end_nav),
               end_nav_date = COALESCE(VALUES(end_nav_date), fund.end_nav_date),
               net_nav = COALESCE(VALUES(net_nav), fund.net_nav),
               nav = COALESCE(VALUES(nav), fund.nav),
               acc_nav = COALESCE(VALUES(acc_nav), fund.acc_nav),
               nav_chg_rt = COALESCE(VALUES(nav_chg_rt), fund.nav_chg_rt),
               nav_date = COALESCE(VALUES(nav_date), fund.nav_date),
               returns = COALESCE(VALUES(returns), fund.returns),
               profile = COALESCE(VALUES(profile), fund.profile),
               payload = COALESCE(VALUES(payload), fund.payload),
               fetched_at = VALUES(fetched_at)
            """;
        foreach (var chunk in rows.Chunk(200))
        {
            var values = chunk.Select((_, i) =>
                $"(@FundCode{i}, @ShortName{i}, @FullName{i}, @FundType{i}, @FundTypeName{i}, @BFundType{i}, @DeriveCode{i}, "
                + $"@IsListTrade{i}, @EstablishDate{i}, @FundCompany{i}, @Manager{i}, @Trustee{i}, @Benchmark{i}, @RiskLevel{i}, "
                + $"@EndNav{i}, @EndNavDate{i}, @NetNav{i}, @Nav{i}, @AccNav{i}, @NavChgRt{i}, @NavDate{i}, "
                + $"@Returns{i}, @Profile{i}, @Payload{i}, @FetchedAt{i})");
            var sql = $"INSERT INTO fund {columns} VALUES " + string.Join(",\n", values) + update;
            var p = new DynamicParameters();
            for (var i = 0; i < chunk.Length; i++)
            {
                var r = chunk[i];
                p.Add($"FundCode{i}", r.FundCode);
                p.Add($"ShortName{i}", r.ShortName);
                p.Add($"FullName{i}", r.FullName);
                p.Add($"FundType{i}", r.FundType);
                p.Add($"FundTypeName{i}", r.FundTypeName);
                p.Add($"BFundType{i}", r.BFundType);
                p.Add($"DeriveCode{i}", r.DeriveCode);
                p.Add($"IsListTrade{i}", r.IsListTrade);
                p.Add($"EstablishDate{i}", r.EstablishDate);
                p.Add($"FundCompany{i}", r.FundCompany);
                p.Add($"Manager{i}", r.Manager);
                p.Add($"Trustee{i}", r.Trustee);
                p.Add($"Benchmark{i}", r.Benchmark);
                p.Add($"RiskLevel{i}", r.RiskLevel);
                p.Add($"EndNav{i}", r.EndNav);
                p.Add($"EndNavDate{i}", r.EndNavDate);
                p.Add($"NetNav{i}", r.NetNav);
                p.Add($"Nav{i}", r.Nav);
                p.Add($"AccNav{i}", r.AccNav);
                p.Add($"NavChgRt{i}", r.NavChgRt);
                p.Add($"NavDate{i}", r.NavDate);
                p.Add($"Returns{i}", r.Returns);
                p.Add($"Profile{i}", r.Profile);
                p.Add($"Payload{i}", r.Payload);
                p.Add($"FetchedAt{i}", r.FetchedAt);
            }
            await conn.ExecuteAsync(new CommandDefinition(sql, p, cancellationToken: ct));
        }
        return rows.Count;
    }

    private static async Task<long> UpsertNavsAsync(MySqlConnection conn, string code, JsonElement datas,
        string fetchedAt, CancellationToken ct)
    {
        if (datas.ValueKind != JsonValueKind.Array) return 0;
        var points = new List<FundNavPoint>();
        foreach (var e in datas.EnumerateArray())
        {
            var date = Date(Str(e, "FSRQ"));
            if (date is null) continue;
            points.Add(new FundNavPoint
            {
                NavDate = date,
                UnitNav = Num(e, "DWJZ"),
                AccNav = Num(e, "LJJZ"),
                NavChgRt = Num(e, "JZZZL")
            });
        }
        if (points.Count == 0) return 0;
        foreach (var chunk in points.Chunk(500))
        {
            var values = chunk.Select((_, i) =>
                $"(@Code{i}, @Date{i}, @Unit{i}, @Acc{i}, @Chg{i}, @NavType{i}, @Fetched{i})");
            var sql = "INSERT INTO fund_nav_daily (fund_code, nav_date, unit_nav, acc_nav, nav_chg_rt, nav_type, fetched_at) VALUES "
                + string.Join(",\n", values) + """
                 ON DUPLICATE KEY UPDATE
                   unit_nav = VALUES(unit_nav), acc_nav = VALUES(acc_nav),
                   nav_chg_rt = VALUES(nav_chg_rt), nav_type = VALUES(nav_type), fetched_at = VALUES(fetched_at)
                """;
            var p = new DynamicParameters();
            for (var i = 0; i < chunk.Length; i++)
            {
                var r = chunk[i];
                p.Add($"Code{i}", code);
                p.Add($"Date{i}", r.NavDate);
                p.Add($"Unit{i}", r.UnitNav);
                p.Add($"Acc{i}", r.AccNav);
                p.Add($"Chg{i}", r.NavChgRt);
                p.Add($"NavType{i}", (string?)null);
                p.Add($"Fetched{i}", fetchedAt);
            }
            await conn.ExecuteAsync(new CommandDefinition(sql, p, cancellationToken: ct));
        }
        return points.Count;
    }

    /// <summary>把 rank 行里的 SYL_* 收益率整理成 JSON 字符串，供主档 returns 列保存。</summary>
    private static string ReturnsJson(JsonElement e)
    {
        var keys = new[] { "SYL_Z", "SYL_Y", "SYL_3Y", "SYL_6Y", "SYL_1N", "SYL_2N", "SYL_3N", "SYL_5N", "SYL_JN", "SYL_LN" };
        var pairs = new List<string>();
        foreach (var key in keys)
        {
            var value = Num(e, key);
            if (value.HasValue)
                pairs.Add($"\"{key}\":{value.Value.ToString("0.####", CultureInfo.InvariantCulture)}");
        }
        return "{" + string.Join(",", pairs) + "}";
    }

    public static decimal? ReturnOf(string? returnsJson, string key)
    {
        if (string.IsNullOrWhiteSpace(returnsJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(returnsJson);
            return doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number
                ? v.GetDecimal() : null;
        }
        catch (JsonException) { return null; }
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) || value == "--" ? null : value;

    private static string? Date(string? value)
    {
        var clean = Clean(value);
        return clean is { Length: >= 10 } ? clean[..10] : null;
    }

    private static decimal? Num(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number) return v.TryGetDecimal(out var d) ? d : null;
        if (v.ValueKind == JsonValueKind.String && decimal.TryParse(Clean(v.GetString()),
                NumberStyles.Any, CultureInfo.InvariantCulture, out var s)) return s;
        return null;
    }
}
