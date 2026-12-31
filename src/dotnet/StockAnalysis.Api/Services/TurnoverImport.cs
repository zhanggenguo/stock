using System.Globalization;
using System.Text;
using System.Text.Json;
using Dapper;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;

namespace StockAnalysis.Api.Services;

/// <summary>
/// 从 data/raw/turnover（或采集批次目录）的原始 JSON 导入个股日成交额/成交量。
/// 按 (company_id, trade_date) 幂等 UPSERT，重复导入不增行。
/// </summary>
public sealed class TurnoverImport(Db db, ILogger<TurnoverImport> logger)
{
    private static readonly string[] SkipFiles = ["manifest.json", "fetch_log.json"];

    public async Task<TurnoverImportResult> ImportMarketTotalsAsync(string rawDirectory, CancellationToken ct = default)
    {
        var result = new TurnoverImportResult();
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(rawDirectory, "market_totals.json"), ct));
        await using var conn = db.Open();
        await using var transaction = await conn.BeginTransactionAsync(ct);
        foreach (var item in doc.RootElement.GetProperty("items").EnumerateArray())
        {
            var date = DateTime.ParseExact(item.GetProperty("trade_date").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var source = MarketDailySource.Normalize(S(item, "source"));
            var sse = decimal.Parse(item.GetProperty("SSE").GetString()!, CultureInfo.InvariantCulture);
            var szse = decimal.Parse(item.GetProperty("SZSE").GetString()!, CultureInfo.InvariantCulture);
            if (sse <= 0 || szse <= 0) throw new InvalidDataException("交易所成交额必须大于零");
            await conn.ExecuteAsync(new CommandDefinition("""
                INSERT INTO market_turnover_total_daily
                  (trade_date, sse_amount, szse_amount, source, sse_source, szse_source, fetched_at)
                VALUES (@Date, @Sse, @Szse, @Source, @SseSource, @SzseSource, NOW())
                ON DUPLICATE KEY UPDATE sse_amount=VALUES(sse_amount), szse_amount=VALUES(szse_amount),
                  source=VALUES(source), sse_source=VALUES(sse_source), szse_source=VALUES(szse_source),
                  fetched_at=VALUES(fetched_at)
                """, new { Date = date, Sse = sse, Szse = szse, Source = source,
                SseSource = MarketDailySource.ExchangeSource(source, "SSE"),
                SzseSource = MarketDailySource.ExchangeSource(source, "SZSE") }, transaction, cancellationToken: ct));
            result.Written++;
        }
        await transaction.CommitAsync(ct);
        result.Rows = result.Written;
        return result;
    }

    public async Task<TurnoverImportResult> ImportAsync(string rawDirectory, CancellationToken ct = default)
    {
        if (!Directory.Exists(rawDirectory))
            throw new DirectoryNotFoundException($"成交额原始目录不存在：{rawDirectory}");

        var result = new TurnoverImportResult();
        var batch = new List<StockTurnover>(500);
        await using var conn = db.Open();

        foreach (var file in Directory.EnumerateFiles(rawDirectory, "*.json")
                     .Where(x => !SkipFiles.Contains(Path.GetFileName(x)))
                     .OrderBy(x => x))
        {
            ct.ThrowIfCancellationRequested();
            result.Scanned++;
            try
            {
                using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(file, ct));
                var root = doc.RootElement;
                var companyId = S(root, "company_id") ?? "";
                var exchange = S(root, "exchange") ?? "";
                var fetchedAt = S(root, "fetched_at") ?? "";
                var source = S(root, "source") ?? "EASTMONEY_KLINE";
                var rawHash = S(root, "raw_hash");
                if (string.IsNullOrEmpty(companyId) ||
                    !root.TryGetProperty("items", out var items) ||
                    items.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var item in items.EnumerateArray())
                {
                    var dateText = S(item, "trade_date");
                    if (string.IsNullOrEmpty(dateText)) continue;
                    if (!DateTime.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out var date))
                        continue;
                    var amount = D(item, "amount");
                    if (amount is null || amount < 0) continue;
                    result.Rows++;
                    batch.Add(new StockTurnover
                    {
                        CompanyId = companyId,
                        TradeDate = date,
                        Exchange = exchange,
                        Volume = D(item, "volume"),
                        Amount = amount.Value,
                        Source = source,
                        RawHash = rawHash,
                        FetchedAt = fetchedAt,
                    });
                }
            }
            catch (Exception ex)
            {
                result.Errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
                logger.LogWarning(ex, "成交额原始文件解析失败 {File}", file);
            }
            if (batch.Count >= 500 && !await WriteBatchAsync())
                return result;
        }
        if (batch.Count > 0) await WriteBatchAsync();
        return result;

        async Task<bool> WriteBatchAsync()
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await UpsertBatchAsync(conn, batch, ct);
                result.Written += batch.Count;
                batch.Clear();
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "成交额记录入库失败");
                result.WriteFailed = true;
                result.Errors.Add("成交额记录入库失败：" + ex.Message);
                return false;
            }
        }
    }

    /// <summary>多值批量 UPSERT：500 行一条语句，避免逐行插入造成的 114 万次往返。</summary>
    private static async Task UpsertBatchAsync(MySqlConnector.MySqlConnection conn,
        IReadOnlyList<StockTurnover> rows, CancellationToken ct)
    {
        var ps = new DynamicParameters();
        var sb = new StringBuilder();
        sb.Append("""
            INSERT INTO stock_turnover_daily (
              company_id, trade_date, exchange, volume, amount, source, raw_hash, fetched_at
            ) VALUES
            """);
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            ps.Add("CompanyId" + i, r.CompanyId);
            ps.Add("TradeDate" + i, r.TradeDate);
            ps.Add("Exchange" + i, r.Exchange);
            ps.Add("Volume" + i, r.Volume);
            ps.Add("Amount" + i, r.Amount);
            ps.Add("Source" + i, r.Source);
            ps.Add("RawHash" + i, r.RawHash);
            ps.Add("FetchedAt" + i, r.FetchedAt);
            sb.Append(i == 0 ? ' ' : ',');
            sb.Append($"(@CompanyId{i}, @TradeDate{i}, @Exchange{i}, @Volume{i}, @Amount{i}, @Source{i}, @RawHash{i}, @FetchedAt{i})");
        }
        sb.Append("""
             ON DUPLICATE KEY UPDATE
              exchange=VALUES(exchange), volume=VALUES(volume), amount=VALUES(amount),
              source=VALUES(source), raw_hash=VALUES(raw_hash), fetched_at=VALUES(fetched_at)
            """);
        await using var transaction = await conn.BeginTransactionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(sb.ToString(), ps, transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);
    }

    private static string? S(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) &&
        v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static decimal? D(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) &&
        v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;
}
