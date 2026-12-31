using System.Globalization;
using System.Net;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace StockAnalysis.Collection;

public sealed record MarketTotal(DateOnly TradeDate, decimal SseAmount, decimal SzseAmount, string Source = "official",
    decimal? SseTotalCap = null, decimal? SseFloatCap = null, decimal? SzseTotalCap = null, decimal? SzseFloatCap = null,
    int? SseListed = null, int? SzseListed = null, decimal? SseAvgPe = null);
public sealed record CollectionProgress(int Done, int Total, int Succeeded, int Failed, string Message);
public sealed record MarketTotalsResult(IReadOnlyList<MarketTotal> Items, List<string> Failures, int Total, int Processed, bool Aborted);

public sealed class MarketSourceException(string source, string detail, Exception inner, bool shouldStop = false)
    : Exception($"{source}请求失败：{detail}", inner)
{
    public bool ShouldStop { get; } = shouldStop;
}

/// <summary>从沪深交易所获取每日 A 股成交额；金额以元返回，不请求个股数据。</summary>
public sealed class MarketTotalsCollector(HttpClient http)
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private readonly SemaphoreSlim _rateGate = new(1, 1);
    private DateTimeOffset _lastRequest = DateTimeOffset.MinValue;
    private TimeSpan _requestInterval = TimeSpan.FromSeconds(0.5);

    private async Task WaitForRequestAsync(CancellationToken ct)
    {
        await _rateGate.WaitAsync(ct);
        try
        {
            var remaining = _lastRequest + _requestInterval - DateTimeOffset.UtcNow;
            if (remaining > TimeSpan.Zero) await Task.Delay(remaining, ct);
            _lastRequest = DateTimeOffset.UtcNow;
        }
        finally { _rateGate.Release(); }
    }

    public async Task<MarketTotalsResult> CollectAsync(DateOnly start, DateOnly end, TimeSpan interval,
        Func<CollectionProgress, CancellationToken, Task>? progress, CancellationToken ct, Action<string>? trace = null, string source = "official")
    {
        if (start > end) throw new ArgumentException("开始日期不能晚于结束日期");
        if (interval < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(interval));
        _requestInterval = interval > TimeSpan.FromSeconds(0.5) ? interval : TimeSpan.FromSeconds(0.5);
        var days = new List<DateOnly>();
        for (var day = start; day <= end; day = day.AddDays(1))
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) days.Add(day);
        var items = new List<MarketTotal>();
        var failures = new List<string>();
        var consecutiveSourceFailures = 0;
        var processed = 0;
        var aborted = false;
        if (progress is not null) await progress(new(0, days.Count, 0, 0, source == "tdx" ? "准备采集通达信盘后包" : "准备采集交易所汇总"), ct);
        for (var i = 0; i < days.Count; i++)
        {
            var day = days[i];
            ct.ThrowIfCancellationRequested();
            string message;
            var stopRequested = false;
            try
            {
                var row = source switch { "official" => await FetchDayAsync(day, ct, trace),
                    "tdx" => await FetchTdxAsync(day, ct, trace), _ => throw new ArgumentException("不支持的数据源") };
                consecutiveSourceFailures = 0;
                if (row is null) message = $"{day:yyyy-MM-dd} 上交所无数据，跳过";
                else { items.Add(row); message = $"{day:yyyy-MM-dd} {(source == "tdx" ? "通达信盘后包" : "交易所汇总")}获取成功"; }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                message = $"{day:yyyy-MM-dd} 获取失败：{ex.Message}";
                failures.Add(message);
                consecutiveSourceFailures = ex is MarketSourceException ? consecutiveSourceFailures + 1 : 0;
                stopRequested = ex is MarketSourceException { ShouldStop: true };
            }
            processed = i + 1;
            aborted = (stopRequested || consecutiveSourceFailures >= 3) && processed < days.Count;
            if (aborted) message += "；数据源限流或持续不可用，已停止剩余日期，可稍后重试。";
            if (progress is not null)
                await progress(new(i + 1, days.Count, items.Count, failures.Count, message), ct);
            if (aborted) break;
            if (interval > TimeSpan.Zero) await Task.Delay(interval, ct);
        }
        return new(items, failures, days.Count, processed, aborted);
    }

    /// <summary>通达信每日盘后包一次下载全部证券；只汇总沪深 A 股代码，口径与交易所汇总可能不同。</summary>
    public async Task<MarketTotal> FetchTdxAsync(DateOnly day, CancellationToken ct, Action<string>? trace = null)
    {
        var date = day.ToString("yyyyMMdd", Invariant);
        var url = $"https://www.tdx.com.cn/products/data/data/g4day/{date}.zip";
        byte[] bytes;
        try
        {
            trace?.Invoke($"通达信盘后包 {date} 开始下载");
            await WaitForRequestAsync(ct);
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new MarketSourceException("通达信", "该日期盘后包不存在（可能休市、尚未发布或历史数据不可用）",
                    new HttpRequestException("HTTP 404", null, HttpStatusCode.NotFound));
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                throw new MarketSourceException("通达信", $"数据源返回 HTTP {(int)response.StatusCode}，请稍后重试",
                    new HttpRequestException($"HTTP {(int)response.StatusCode}"), true);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > 15_000_000) throw new InvalidDataException("通达信盘后包过大");
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920]; int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > 15_000_000) throw new InvalidDataException("通达信盘后包过大");
                await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
            }
            bytes = buffer.ToArray();
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or IOException or OperationCanceledException)
        { throw new MarketSourceException("通达信", ex.GetBaseException().Message, ex); }
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        decimal total(string market, string[] prefixes)
        {
            var suffix = date[2..];
            var cod = zip.GetEntry($"{market}{suffix}.cod") ?? throw new InvalidDataException("盘后包缺少证券代码表");
            var md = zip.GetEntry($"{market}{suffix}.md1") ?? throw new InvalidDataException("盘后包缺少行情文件");
            if (cod.Length > 20_000_000 || md.Length > 60_000_000 || cod.Length % 150 != 0 || md.Length % 512 != 0 || cod.Length / 150 != md.Length / 512)
                throw new InvalidDataException("盘后包格式或文件长度异常");
            static byte[] Load(ZipArchiveEntry e) { using var stream = e.Open(); using var mem = new MemoryStream(); stream.CopyTo(mem); return mem.ToArray(); }
            var codes = Load(cod); var data = Load(md); var seenCodes = new HashSet<string>(); var seenSeq = new HashSet<int>();
            decimal sum = 0; var count = 0;
            for (var offset = 0; offset < codes.Length; offset += 150)
            {
                var code = Encoding.ASCII.GetString(codes, offset, 6);
                var seq = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(codes.AsSpan(offset + 32, 2));
                if (code.Length != 6 || code.Any(c => c < '0' || c > '9') || !seenCodes.Add(code) || !seenSeq.Add(seq) || seq * 512 + 512 > data.Length)
                    throw new InvalidDataException("盘后包证券代码或行情索引异常");
                if (!prefixes.Any(code.StartsWith)) continue;
                var position = seq * 512;
                var close = BitConverter.Int64BitsToDouble(System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(position + 36, 8)));
                var amount = BitConverter.Int64BitsToDouble(System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(position + 72, 8)));
                if (!double.IsFinite(close) || !double.IsFinite(amount) || amount < 0) throw new InvalidDataException("盘后包价格或成交额异常");
                if (close <= 0) continue;
                sum += (decimal)amount; count++;
            }
            if (count < 1000 || sum <= 0) throw new InvalidDataException($"盘后包 {market} A 股记录不完整（{count} 条）");
            return decimal.Round(sum, 2);
        }
        return new(day, total("sh", ["600", "601", "603", "605", "688", "689"]),
            total("sz", ["000", "001", "002", "003", "300", "301"]), "tdx");
    }

    public async Task<MarketTotal?> FetchDayAsync(DateOnly day, CancellationToken ct, Action<string>? trace = null)
    {
        var date = day.ToString("yyyy-MM-dd", Invariant);
        var historical = day <= new DateOnly(2021, 12, 24);
        var sseParameters = historical
            ? new Dictionary<string, string> { ["sqlId"] = "COMMON_SSE_SJ_GPSJ_CJGK_DAYCJGK_C", ["stockType"] = "90", ["searchDate"] = date }
            : new Dictionary<string, string> { ["sqlId"] = "COMMON_SSE_SJ_GPSJ_CJGK_MRGK_C", ["PRODUCT_CODE"] = "01,02,03,11,17", ["type"] = "inParams", ["SEARCH_DATE"] = date };
        using var sse = await GetJsonAsync("https://query.sse.com.cn/commonQuery.do", sseParameters,
            "https://www.sse.com.cn/", "上交所", ct, trace);
        if (!sse.RootElement.TryGetProperty("result", out var results) || results.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("上交所返回格式异常");
        if (results.GetArrayLength() == 0) return null;
        var productField = historical ? "PRODUCT_TYPE" : "PRODUCT_CODE";
        var mainCode = historical ? "1" : "01";
        var starCode = historical ? "48" : "03";
        var sh = results.EnumerateArray().Where(x => Text(x, productField) == mainCode || Text(x, productField) == starCode)
            .ToDictionary(x => Text(x, productField));
        if (!sh.ContainsKey(mainCode) || (day >= new DateOnly(2019, 7, 22) && !sh.ContainsKey(starCode)) ||
            sh.Values.Any(x => historical
                ? !Text(x, "CAL_DATE").StartsWith(date + " ", StringComparison.Ordinal)
                : Text(x, "TRADE_DATE") != day.ToString("yyyyMMdd", Invariant)))
            throw new InvalidDataException("上交所数据不完整或日期不匹配");
        var amountField = historical ? "TX_AMOUNT" : "TRADE_AMT";
        var shAmount = (Number(sh[mainCode], amountField) + (sh.TryGetValue(starCode, out var star) ? Number(star, amountField) : 0m)) * 100_000_000m;
        // 市值字段同时来自同一接口，不额外请求；缺字段时留 null，避免破坏仅测成交额的旧用例。
        var capField = historical ? "MKT_VALUE" : "TOTAL_VALUE";
        var floatField = historical ? "NEGOTIABLE_VALUE" : "NEGO_VALUE";
        var sseTotalCap = SumNullable(sh.Values, capField) * 100_000_000m;
        var sseFloatCap = SumNullable(sh.Values, floatField) * 100_000_000m;
        var sseListed = historical ? null : SumInt(sh.Values, "LIST_NUM");
        var sseAvgPe = historical ? null : TryDecimal(sh[mainCode], "AVG_PE_RATE");

        using var szse = await GetJsonAsync("https://www.szse.cn/api/report/ShowReport/data", new()
        {
            ["SHOWTYPE"] = "JSON", ["CATALOGID"] = "1803_sczm", ["TABKEY"] = "tab1", ["txtQueryDate"] = date
        }, "https://www.szse.cn/", "深交所", ct, trace);
        if (szse.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidDataException("深交所返回格式异常");
        var tab = szse.RootElement.EnumerateArray().FirstOrDefault(x =>
            x.TryGetProperty("metadata", out var metadata) && Text(metadata, "tabkey") == "tab1");
        if (tab.ValueKind != JsonValueKind.Object || !tab.TryGetProperty("metadata", out var meta) || Text(meta, "subname") != date)
            throw new InvalidDataException("深交所数据日期不匹配");
        if (!meta.TryGetProperty("cols", out var cols) || !Text(cols, "cjje").Contains("亿元"))
            throw new InvalidDataException("深交所成交额单位发生变化");
        if (meta.TryGetProperty("cols", out var capCols) && Text(capCols, "sjzz") is { Length: > 0 } capUnit && !capUnit.Contains("亿元"))
            throw new InvalidDataException("深交所总市值单位发生变化");
        if (!tab.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("深交所数据不完整");
        var rows = data.EnumerateArray().Where(x =>
            WebUtility.HtmlDecode(Text(x, "lbmc")).Trim() is "主板A股" or "创业板A股" or "创业板" or "中小板")
            .ToDictionary(x => WebUtility.HtmlDecode(Text(x, "lbmc")).Trim());
        var hasGrowth = rows.ContainsKey("创业板A股") || rows.ContainsKey("创业板");
        var needsSme = day >= new DateOnly(2004, 6, 25) && day < new DateOnly(2021, 4, 6);
        if (!rows.ContainsKey("主板A股") || (day >= new DateOnly(2009, 10, 30) && !hasGrowth) ||
            (rows.ContainsKey("创业板A股") && rows.ContainsKey("创业板")) || (needsSme && !rows.ContainsKey("中小板")) ||
            (!needsSme && rows.ContainsKey("中小板")))
            throw new InvalidDataException("深交所 A 股数据不完整");
        var szAmount = (Number(rows["主板A股"], "cjje") +
            (rows.TryGetValue("创业板A股", out var growthA) ? Number(growthA, "cjje") : rows.TryGetValue("创业板", out var growth) ? Number(growth, "cjje") : 0m) +
            (rows.TryGetValue("中小板", out var sme) ? Number(sme, "cjje") : 0m)) * 100_000_000m;
        if (shAmount <= 0 || szAmount <= 0) throw new InvalidDataException("交易所成交额无效");
        var szseTotalCap = SumNullable(rows.Values, "sjzz") * 100_000_000m;
        var szseFloatCap = SumNullable(rows.Values, "ltsz") * 100_000_000m;
        var szseListed = SumInt(rows.Values, "zqsl");
        return new(day, shAmount, szAmount, "official",
            sseTotalCap, sseFloatCap, szseTotalCap, szseFloatCap,
            sseListed, szseListed, sseAvgPe);
    }

    private async Task<JsonDocument> GetJsonAsync(string url, Dictionary<string, string> parameters, string referer, string source, CancellationToken ct, Action<string>? trace)
    {
        var query = string.Join("&", parameters.Select(x => $"{Uri.EscapeDataString(x.Key)}={Uri.EscapeDataString(x.Value)}"));
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                trace?.Invoke($"{source}请求第 {attempt + 1} 次");
                await WaitForRequestAsync(ct);
                using var request = new HttpRequestMessage(HttpMethod.Get, url + "?" + query);
                request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120 Safari/537.36");
                request.Headers.Referrer = new Uri(referer);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(20));
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                    throw new MarketSourceException(source, $"数据源返回 HTTP {(int)response.StatusCode}，请稍后重试",
                        new HttpRequestException($"HTTP {(int)response.StatusCode}"), true);
                if (response.StatusCode == HttpStatusCode.ServiceUnavailable && response.Headers.RetryAfter is { } retry)
                {
                    var retryDelay = retry.Delta ?? (retry.Date - DateTimeOffset.UtcNow) ?? TimeSpan.Zero;
                    if (retryDelay > TimeSpan.FromSeconds(60))
                        throw new MarketSourceException(source, $"数据源要求稍后重试（{retry}）",
                            new HttpRequestException("HTTP 503"), true);
                    if (attempt < 2 && retryDelay > TimeSpan.Zero)
                    {
                        trace?.Invoke($"{source}要求等待 {retryDelay.TotalSeconds:0} 秒后重试");
                        await Task.Delay(retryDelay, ct);
                    }
                }
                response.EnsureSuccessStatusCode();
                await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
                return await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
            }
            catch (Exception ex) when (attempt < 2 && !ct.IsCancellationRequested &&
                ex is HttpRequestException or IOException or JsonException or OperationCanceledException)
            {
                trace?.Invoke($"{source}请求失败，第 {attempt + 1} 次：{ex.GetBaseException().Message}，准备重试");
                await Task.Delay(TimeSpan.FromSeconds((attempt + 1) * 2), ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested &&
                ex is HttpRequestException or IOException or JsonException or OperationCanceledException)
            {
                var detail = ex is OperationCanceledException ? "请求超时" : ex.GetBaseException().Message;
                throw new MarketSourceException(source, detail, ex);
            }
        }
    }

    private static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";
    private static decimal Number(JsonElement element, string name) =>
        decimal.Parse(Text(element, name), NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint, Invariant);

    private static decimal? TryDecimal(JsonElement element, string name)
    {
        var text = Text(element, name).Trim();
        return decimal.TryParse(text, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint, Invariant, out var value)
            ? value : null;
    }

    /// <summary>全部类别都有该字段才求和；任一为 "-" 或缺字段则返回 null，避免把半市场当成总量。</summary>
    private static decimal? SumNullable(IEnumerable<JsonElement> elements, string name)
    {
        decimal sum = 0;
        foreach (var e in elements)
        {
            var value = TryDecimal(e, name);
            if (value is null) return null;
            sum += value.Value;
        }
        return sum;
    }

    private static int? SumInt(IEnumerable<JsonElement> elements, string name)
    {
        int sum = 0;
        foreach (var e in elements)
        {
            var text = Text(e, name).Trim();
            if (!int.TryParse(text, NumberStyles.AllowThousands, Invariant, out var value)) return null;
            sum += value;
        }
        return sum;
    }
}
