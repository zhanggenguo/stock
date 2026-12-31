using System.Globalization;
using System.Text.Json;
using Dapper;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;

namespace StockAnalysis.Api.Services;

/// <summary>导入每日市值批次，按交易日覆盖沪深分项和来源。</summary>
public sealed class MarketCapImport(Db db)
{
    public async Task<MarketCapImportResult> ImportOfficialAsync(string rawDirectory, CancellationToken ct = default)
    {
        var path = Path.Combine(rawDirectory, "market_cap_official.json");
        if (!File.Exists(path)) throw new FileNotFoundException("官方总市值原始文件不存在", path);

        var result = new MarketCapImportResult();
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(path, ct));
        await using var conn = db.Open();
        await using var transaction = await conn.BeginTransactionAsync(ct);
        foreach (var item in doc.RootElement.GetProperty("items").EnumerateArray())
        {
            var date = DateTime.ParseExact(S(item, "trade_date")!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            (decimal Total, decimal? Float, int? Listed, decimal? Pe) ReadExchange(string exchange)
            {
                if (!item.TryGetProperty(exchange, out var block) || block.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException($"{date:yyyy-MM-dd} 缺少 {exchange} 官方总市值");
                var totalCap = decimal.Parse(S(block, "total_cap")!, CultureInfo.InvariantCulture);
                var floatCap = D(block, "float_cap");
                if (totalCap <= 0) throw new InvalidDataException($"{date:yyyy-MM-dd} {exchange} 官方总市值无效");
                return (totalCap, floatCap, I(block, "listed_count"), D(block, "avg_pe"));
            }
            var sse = ReadExchange("SSE");
            var szse = ReadExchange("SZSE");
            var source = MarketDailySource.Normalize(S(item, "source"));
            await conn.ExecuteAsync(new CommandDefinition("""
                INSERT INTO market_cap_total_daily
                  (trade_date, sse_total_cap, szse_total_cap, sse_float_cap, szse_float_cap,
                   sse_listed_count, szse_listed_count, sse_avg_pe, szse_avg_pe,
                   source, sse_source, szse_source, fetched_at)
                VALUES (@Date, @SseTotal, @SzseTotal, @SseFloat, @SzseFloat,
                  @SseListed, @SzseListed, @SsePe, @SzsePe, @Source, @SseSource, @SzseSource, NOW())
                ON DUPLICATE KEY UPDATE sse_total_cap=VALUES(sse_total_cap), szse_total_cap=VALUES(szse_total_cap),
                  sse_float_cap=VALUES(sse_float_cap), szse_float_cap=VALUES(szse_float_cap),
                  sse_listed_count=VALUES(sse_listed_count), szse_listed_count=VALUES(szse_listed_count),
                  sse_avg_pe=VALUES(sse_avg_pe), szse_avg_pe=VALUES(szse_avg_pe),
                  source=VALUES(source), sse_source=VALUES(sse_source), szse_source=VALUES(szse_source),
                  fetched_at=VALUES(fetched_at)
                """, new
            {
                Date = date, SseTotal = sse.Total, SzseTotal = szse.Total, SseFloat = sse.Float, SzseFloat = szse.Float,
                SseListed = sse.Listed, SzseListed = szse.Listed, SsePe = sse.Pe, SzsePe = szse.Pe, Source = source,
                SseSource = MarketDailySource.ExchangeSource(source, "SSE"),
                SzseSource = MarketDailySource.ExchangeSource(source, "SZSE")
            }, transaction, cancellationToken: ct));
            result.Written++;
            result.Rows++;
        }
        await transaction.CommitAsync(ct);
        return result;
    }

    private static string? S(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) &&
        v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static decimal? D(JsonElement e, string name)
    {
        var text = S(e, name);
        return decimal.TryParse(text, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static int? I(JsonElement e, string name)
    {
        var text = S(e, name);
        return int.TryParse(text, NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var value) ? value : null;
    }
}
