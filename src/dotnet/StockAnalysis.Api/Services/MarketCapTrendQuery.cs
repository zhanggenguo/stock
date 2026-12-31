using Dapper;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;

namespace StockAnalysis.Api.Services;

/// <summary>总市值趋势直接读取每日汇总的沪深分项。</summary>
public sealed class MarketCapTrendQuery(Db db)
{
    public async Task<MarketCapTrendResult> TrendAsync(DateTime? from, DateTime? to,
        string? exchange, CancellationToken ct = default)
    {
        var where = new List<string>();
        var args = new DynamicParameters();
        if (from.HasValue)
        {
            where.Add("trade_date >= @From");
            args.Add("From", from.Value.Date);
        }
        if (to.HasValue)
        {
            where.Add("trade_date <= @To");
            args.Add("To", to.Value.Date);
        }
        if (exchange is "SSE" or "SZSE")
        {
            where.Add("exchange = @Exchange");
            args.Add("Exchange", exchange);
        }
        var clause = where.Count == 0 ? "" : " WHERE " + string.Join(" AND ", where);
        var sql = $"""
            SELECT trade_date AS TradeDate, exchange AS Exchange, total_cap AS TotalCap,
                   float_cap AS FloatCap, listed_count AS ListedCount, avg_pe AS AvgPe, source AS Source
            FROM (
              SELECT trade_date, 'SSE' AS exchange, sse_total_cap AS total_cap, sse_float_cap AS float_cap,
                     sse_listed_count AS listed_count, sse_avg_pe AS avg_pe, sse_source AS source
              FROM market_cap_total_daily WHERE sse_total_cap IS NOT NULL
              UNION ALL
              SELECT trade_date, 'SZSE', szse_total_cap, szse_float_cap, szse_listed_count, szse_avg_pe, szse_source
              FROM market_cap_total_daily WHERE szse_total_cap IS NOT NULL
            ) daily
            {clause}
            ORDER BY trade_date, exchange
            """;
        await using var conn = db.Open();
        var rows = (await conn.QueryAsync<MarketCapOfficialRow>(
            new CommandDefinition(sql, args, commandTimeout: 120, cancellationToken: ct))).ToList();

        var items = new List<MarketCapPoint>();
        if (exchange is "SSE" or "SZSE")
        {
            foreach (var r in rows)
            {
                var point = new MarketCapPoint
                {
                    TradeDate = r.TradeDate, TotalCap = r.TotalCap, FloatCap = r.FloatCap,
                    ListedCount = r.ListedCount, AvgPe = r.AvgPe,
                    SseTotalWanYi = exchange == "SSE" ? decimal.Round(r.TotalCap / 1e12m, 4) : null,
                    SzseTotalWanYi = exchange == "SZSE" ? decimal.Round(r.TotalCap / 1e12m, 4) : null,
                };
                items.Add(point);
            }
        }
        else
        {
            foreach (var group in rows.GroupBy(r => r.TradeDate.Date).OrderBy(g => g.Key))
            {
                var sse = group.FirstOrDefault(r => r.Exchange == "SSE");
                var szse = group.FirstOrDefault(r => r.Exchange == "SZSE");
                // 沪深必须成对出现才算全市场总量，避免半市场被误读为全市场。
                if (sse is null || szse is null) continue;
                items.Add(new MarketCapPoint
                {
                    TradeDate = group.Key,
                    TotalCap = sse.TotalCap + szse.TotalCap,
                    FloatCap = sse.FloatCap.HasValue && szse.FloatCap.HasValue
                        ? sse.FloatCap + szse.FloatCap : null,
                    SseTotalWanYi = decimal.Round(sse.TotalCap / 1e12m, 4),
                    SzseTotalWanYi = decimal.Round(szse.TotalCap / 1e12m, 4),
                    ListedCount = (sse.ListedCount ?? 0) + (szse.ListedCount ?? 0),
                    AvgPe = sse.AvgPe,
                });
            }
        }

        for (var i = 0; i < items.Count; i++)
        {
            var row = items[i];
            if (i > 0 && items[i - 1].TotalCap != 0)
                row.TotalChgPct = decimal.Round((row.TotalCap - items[i - 1].TotalCap)
                    / items[i - 1].TotalCap * 100m, 2);
            if (i >= 4)
                row.TotalMa5 = decimal.Round(items.Skip(i - 4).Take(5).Average(x => x.TotalWanYi), 4);
        }

        var result = new MarketCapTrendResult
        {
            Items = items,
            RowCount = rows.Count,
            Exchange = exchange ?? "",
            LatestTradeDate = items.Count > 0 ? items[^1].TradeDate : null,
            LatestListedCount = items.Count > 0 ? items[^1].ListedCount : null,
        };
        if (items.Count > 0)
        {
            result.LatestTotalWanYi = items[^1].TotalWanYi;
            result.LatestFloatWanYi = items[^1].FloatWanYi;
            result.AverageTotalWanYi = decimal.Round(items.Average(x => x.TotalWanYi), 4);
            var peak = items.OrderByDescending(x => x.TotalWanYi).First();
            var trough = items.OrderBy(x => x.TotalWanYi).First();
            result.PeakTotalWanYi = peak.TotalWanYi;
            result.PeakDate = peak.DateText;
            result.TroughTotalWanYi = trough.TotalWanYi;
            result.TroughDate = trough.DateText;
            if (items[0].TotalCap != 0)
                result.ChangePct = decimal.Round((items[^1].TotalCap - items[0].TotalCap)
                    / items[0].TotalCap * 100m, 2);
        }
        return result;
    }
}
