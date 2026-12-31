using Dapper;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;

namespace StockAnalysis.Api.Services;

/// <summary>
/// 全市场成交额趋势：读取按交易日保存的沪深汇总数据。
/// </summary>
public sealed class MarketTurnoverQuery(Db db)
{
    public async Task<TurnoverTrendResult> TrendAsync(DateTime? from, DateTime? to,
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
        await using var conn = db.Open();
        var items = new List<TurnoverPoint>();

        // 全市场只在沪深均存在时采用，避免把半市场误作总量。
        if (string.IsNullOrWhiteSpace(exchange) || exchange is "SSE" or "SZSE")
        {
            var amount = exchange switch { "SSE" => "sse_amount", "SZSE" => "szse_amount", _ => "(sse_amount + szse_amount)" };
            var source = exchange switch { "SSE" => "sse_source", "SZSE" => "szse_source", _ => "source" };
            var summaryWhere = where.Append(amount + " IS NOT NULL");
            items = (await conn.QueryAsync<TurnoverPoint>(new CommandDefinition($"""
                SELECT trade_date AS TradeDate, {amount} AS Amount, {source} AS DataSource
                FROM market_turnover_total_daily WHERE {string.Join(" AND ", summaryWhere)}
                ORDER BY trade_date
                """, args, cancellationToken: ct))).ToList();
            foreach (var total in items)
            {
                var provider = total.DataSource switch
                {
                    "TDX" or "TDX_DAILY" => "通达信A股日汇总",
                    "OFFICIAL" or "SSE_OFFICIAL" or "SZSE_OFFICIAL" => "交易所A股汇总",
                    "MIXED" => "多来源汇总",
                    _ => total.DataSource + " 汇总"
                };
                total.DataSource = string.IsNullOrWhiteSpace(exchange) ? $"{provider}（沪深）" : $"{provider}（{exchange}）";
                total.HasVolume = false;
            }
        }

        // 环比、5 日均线与平均成交价都在服务端算好，客户端只负责绑定与绘图。
        for (var i = 0; i < items.Count; i++)
        {
            var row = items[i];
            // volume 单位是手（1 手 = 100 股），amount 单位是元，故元/股 = 元 ÷ (手 × 100)。
            row.AvgPrice = row.HasVolume && row.Volume > 0
                ? decimal.Round(row.Amount / (row.Volume * 100m), 2)
                : null;
            if (i > 0 && row.DataSource == items[i - 1].DataSource && items[i - 1].Amount != 0)
                row.AmountChgPct = decimal.Round((row.Amount - items[i - 1].Amount)
                    / items[i - 1].Amount * 100m, 2);
            if (i > 0 && row.HasVolume && items[i - 1].HasVolume && items[i - 1].Volume != 0)
                row.VolumeChgPct = decimal.Round((row.Volume - items[i - 1].Volume)
                    / items[i - 1].Volume * 100m, 2);
            if (i >= 4 && items.Skip(i - 4).Take(5).All(x => x.DataSource == row.DataSource))
            {
                row.AmountMa5 = decimal.Round(items.Skip(i - 4).Take(5).Average(x => x.AmountYi), 2);
                if (items.Skip(i - 4).Take(5).All(x => x.HasVolume))
                    row.VolumeMa5 = decimal.Round(items.Skip(i - 4).Take(5).Average(x => x.VolumeYiShou), 2);
            }
        }

        var result = new TurnoverTrendResult
        {
            Items = items,
            RowCount = items.Sum(x => x.CompanyCount),
            Exchange = exchange ?? "",
            LatestTradeDate = items.Count > 0 ? items[^1].TradeDate : null,
        };
        if (items.Count > 0)
        {
            result.LatestAmountYi = items[^1].AmountYi;
            result.LatestVolumeYiShou = items[^1].HasVolume ? items[^1].VolumeYiShou : null;
            result.AverageAmountYi = decimal.Round(items.Average(x => x.AmountYi), 2);
            var peak = items.OrderByDescending(x => x.AmountYi).First();
            result.PeakAmountYi = peak.AmountYi;
            result.PeakAmountDate = peak.DateText;
            result.TroughAmountYi = items.Min(x => x.AmountYi);
        }
        return result;
    }
}
