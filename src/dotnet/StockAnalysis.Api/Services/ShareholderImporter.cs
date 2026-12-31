using System.Globalization;
using System.Text.Json;
using Dapper;
using MySqlConnector;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;

namespace StockAnalysis.Api.Services;

/// <summary>
/// 把东财 ShareholderResearch 的 payload.holder 节点解析入库。
/// 无 holder 节点或字段缺失时静默跳过，保证旧原始文件也能正常导入公司基本信息。
/// </summary>
public sealed class ShareholderImporter(ILogger<ShareholderImporter> logger)
{
    // category -> holder 节点里的数组键
    private static readonly (string Category, string Key)[] Groups =
    [
        ("controller", "sjkzr"),
        ("sdgd", "sdgd"),
        ("sdltgd", "sdltgd"),
        ("gdrs", "gdrs"),
        ("jgcc", "jgcc"),
        ("jjcg", "jjcg")
    ];

    /// <summary>解析单个原始文件并写入股东表。
    /// 幂等粒度为 (company_id, category, report_date)：只覆盖本文件中出现的报告期，
    /// 其他报告期保留，因此重复导入历史批次不会冲掉已有期数，也不会产生重复行。
    /// conn 由调用方复用（导入多家公司时避免反复开连接）。</summary>
    public async Task<int> ImportOneAsync(MySqlConnection conn, JsonElement root, string fetchedAt, CancellationToken ct = default)
    {
        if (!root.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object ||
            !payload.TryGetProperty("holder", out var holder) || holder.ValueKind != JsonValueKind.Object)
        {
            logger.LogDebug("股东信息缺失 payload.holder，跳过");
            return 0;
        }

        var companyId = GetString(root, "company_id");
        if (string.IsNullOrEmpty(companyId))
        {
            logger.LogDebug("股东信息缺失 company_id，跳过");
            return 0;
        }

        var rows = new List<Shareholder>();
        foreach (var (category, key) in Groups)
        {
            if (!holder.TryGetProperty(key, out var arr) || arr.ValueKind != JsonValueKind.Array) continue;
            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                rows.Add(Map(companyId, category, item, fetchedAt));
            }
        }
        if (rows.Count == 0) return 0;

        // <=> 是 MySQL 的空安全等号：controller 类没有报告期（NULL），也能精确覆盖。
        var periods = rows.Select(r => (Category: r.Category, ReportDate: r.ReportDate)).Distinct().ToList();
        foreach (var period in periods)
        {
            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM company_shareholder WHERE company_id = @companyId AND category = @category AND report_date <=> @reportDate",
                new { companyId, category = period.Category, reportDate = period.ReportDate },
                cancellationToken: ct));
        }

        // 多值批量 INSERT：一条语句写入该公司全部股东行，避免逐行往返（5000+ 家时差异巨大）。
        var values = rows.Select((r, i) => $""""
            (@CompanyId{i}, @Category{i}, @ReportDate{i}, @HolderRank{i}, @HolderName{i}, @HolderType{i}, @SharesType{i},
             @HoldNum{i}, @HoldNumRatio{i}, @FreeHoldRatio{i}, @HoldNumChange{i}, @ChangeRatio{i},
             @HolderTotalNum{i}, @Payload{i}, @FetchedAt{i})
            """");
        const string head = """
            INSERT INTO company_shareholder
              (company_id, category, report_date, holder_rank, holder_name, holder_type, shares_type,
               hold_num, hold_num_ratio, free_hold_ratio, hold_num_change, change_ratio,
               holder_total_num, payload, fetched_at)
            VALUES
            """;
        var sql = head + string.Join(",\n", values);
        var p = new DynamicParameters();
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            p.Add($"CompanyId{i}", r.CompanyId);
            p.Add($"Category{i}", r.Category);
            p.Add($"ReportDate{i}", r.ReportDate);
            p.Add($"HolderRank{i}", r.HolderRank);
            p.Add($"HolderName{i}", r.HolderName);
            p.Add($"HolderType{i}", r.HolderType);
            p.Add($"SharesType{i}", r.SharesType);
            p.Add($"HoldNum{i}", r.HoldNum);
            p.Add($"HoldNumRatio{i}", r.HoldNumRatio);
            p.Add($"FreeHoldRatio{i}", r.FreeHoldRatio);
            p.Add($"HoldNumChange{i}", r.HoldNumChange);
            p.Add($"ChangeRatio{i}", r.ChangeRatio);
            p.Add($"HolderTotalNum{i}", r.HolderTotalNum);
            p.Add($"Payload{i}", r.Payload);
            p.Add($"FetchedAt{i}", r.FetchedAt);
        }
        await conn.ExecuteAsync(new CommandDefinition(sql, p, cancellationToken: ct));
        return rows.Count;
    }

    private static Shareholder Map(string companyId, string category, JsonElement e, string fetchedAt)
    {
        // 报告期：sdgd/sdltgd/gdrs 用 END_DATE，jgcc/jjcg 用 REPORT_DATE，controller 无
        var reportDate = GetString(e, "END_DATE") ?? GetString(e, "REPORT_DATE");
        if (reportDate is { Length: >= 10 }) reportDate = reportDate[..10];

        return new Shareholder
        {
            CompanyId = companyId,
            Category = category,
            ReportDate = reportDate,
            // 排名：sdgd/sdltgd 有；基金持股用 HOLDER_CODE 顺序无所谓
            HolderRank = GetInt(e, "HOLDER_RANK"),
            HolderName = GetString(e, "HOLDER_NAME"),
            HolderType = GetString(e, "HOLDER_TYPE") ?? GetString(e, "ORG_TYPE"),
            SharesType = GetString(e, "SHARES_TYPE"),
            HoldNum = GetDecimal(e, "HOLD_NUM") ?? GetDecimal(e, "TOTAL_SHARES") ?? GetDecimal(e, "TOTAL_FREE_SHARES"),
            HoldNumRatio = GetDecimal(e, "HOLD_NUM_RATIO") ?? GetDecimal(e, "TOTALSHARES_RATIO")
                           ?? GetDecimal(e, "TOTAL_SHARES_RATIO") ?? GetDecimal(e, "HOLD_RATIO"),
            FreeHoldRatio = GetDecimal(e, "FREE_HOLDNUM_RATIO") ?? GetDecimal(e, "FREESHARES_RATIO"),
            // HOLD_NUM_CHANGE 可能是“增加/-/不变”等文字，仅数字才入列
            HoldNumChange = GetDecimal(e, "HOLD_NUM_CHANGE"),
            ChangeRatio = SafeRatio(GetDecimal(e, "CHANGE_RATIO") ?? GetDecimal(e, "TOTAL_NUM_RATIO")),
            HolderTotalNum = GetLong(e, "HOLDER_TOTAL_NUM"),
            Payload = e.GetRawText(),
            FetchedAt = fetchedAt
        };
    }

    // change_ratio 列是 DECIMAL(12,6)，上限 999999.999999。
    // 东财个别 gdrs 行的 TOTAL_NUM_RATIO（股东户数变动）可达千万级，是源数据异常值；
    // 超出范围时置空以免整批 INSERT 失败，原始值仍完整保留在 payload JSON 中。
    private const decimal RatioLimit = 999999.999999m;
    private static decimal? SafeRatio(decimal? value) =>
        value.HasValue && value.Value >= -RatioLimit && value.Value <= RatioLimit ? value : null;

    private static string? GetString(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static decimal? GetDecimal(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number) return v.TryGetDecimal(out var d) ? d : null;
        if (v.ValueKind == JsonValueKind.String && decimal.TryParse(v.GetString(), NumberStyles.Any,
                CultureInfo.InvariantCulture, out var s)) return s;
        return null;
    }

    private static long? GetLong(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number) return v.TryGetInt64(out var l) ? l : null;
        if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), out var s)) return s;
        return null;
    }

    private static int? GetInt(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number) return v.TryGetInt32(out var i) ? i : null;
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var s)) return s;
        return null;
    }
}
