using Dapper;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;

namespace StockAnalysis.Api.Services;

public sealed class MarketStatisticsQuery(Db db)
{
    public async Task<MarketStatisticsResult> QueryAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        const string capSql = """
            SELECT trade_date AS TradeDate, 'SSE' AS Exchange, sse_total_cap AS TotalCap, sse_float_cap AS FloatCap
            FROM market_cap_total_daily WHERE trade_date BETWEEN @From AND @To AND sse_total_cap IS NOT NULL
            UNION ALL
            SELECT trade_date, 'SZSE', szse_total_cap, szse_float_cap
            FROM market_cap_total_daily WHERE trade_date BETWEEN @From AND @To AND szse_total_cap IS NOT NULL
            """;
        const string turnoverSql = """
            SELECT trade_date AS TradeDate, 'SSE' AS Exchange, sse_amount AS Amount, sse_source AS Source
            FROM market_turnover_total_daily WHERE trade_date BETWEEN @From AND @To AND sse_amount IS NOT NULL
            UNION ALL
            SELECT trade_date, 'SZSE', szse_amount, szse_source
            FROM market_turnover_total_daily WHERE trade_date BETWEEN @From AND @To AND szse_amount IS NOT NULL
            """;
        var args = new { From = from.ToDateTime(TimeOnly.MinValue), To = to.ToDateTime(TimeOnly.MinValue) };
        await using var conn = db.Open();
        var caps = await conn.QueryAsync<StatisticsCapRow>(new CommandDefinition(capSql, args, cancellationToken: ct));
        var amounts = (await conn.QueryAsync<StatisticsTurnoverRow>(new CommandDefinition(turnoverSql, args, cancellationToken: ct))).ToList();
        return new(from.ToString("yyyy-MM-dd"), to.ToString("yyyy-MM-dd"), Combine(caps, amounts));
    }

    // 按日期合并两类指标；各指标分别要求同日沪深齐全。
    public static IReadOnlyList<MarketStatisticsPoint> Combine(IEnumerable<StatisticsCapRow> caps,
        IEnumerable<StatisticsTurnoverRow> amounts)
    {
        var capGroups = caps.ToLookup(x => x.TradeDate.Date);
        var amountGroups = amounts.ToLookup(x => x.TradeDate.Date);
        var dates = capGroups.Select(x => x.Key).Union(amountGroups.Select(x => x.Key)).Order();
        var result = new List<MarketStatisticsPoint>();
        foreach (var date in dates)
        {
            var sCap = capGroups[date].FirstOrDefault(x => x.Exchange == "SSE");
            var zCap = capGroups[date].FirstOrDefault(x => x.Exchange == "SZSE");
            StatisticsTurnoverRow? Pick(string exchange) => amountGroups[date]
                .LastOrDefault(x => x.Exchange == exchange && x.Amount > 0 && x.Source != "STOCK");
            var sAmount = Pick("SSE");
            var zAmount = Pick("SZSE");
            decimal? total = sCap is not null && zCap is not null ? sCap.TotalCap + zCap.TotalCap : null;
            decimal? floating = sCap?.FloatCap is decimal sf && zCap?.FloatCap is decimal zf ? sf + zf : null;
            var compatible = sAmount is not null && zAmount is not null;
            decimal? amount = compatible ? sAmount!.Amount + zAmount!.Amount : null;
            string? source = !compatible ? null : sAmount!.Source == "SSE_OFFICIAL" && zAmount!.Source == "SZSE_OFFICIAL" ? "OFFICIAL"
                : sAmount.Source == "TDX_DAILY" && zAmount!.Source == "TDX_DAILY" ? "TDX"
                : sAmount.Source == zAmount!.Source ? sAmount.Source : "MIXED";
            decimal? ratio = total > 0 && amount >= 0 ? amount / total * 100m : null;
            if (total.HasValue || amount.HasValue)
                result.Add(new(date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), total, floating, amount, ratio, source));
        }
        return result;
    }
}
