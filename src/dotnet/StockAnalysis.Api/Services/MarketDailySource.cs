namespace StockAnalysis.Api.Services;

// 日汇总由最后一次采集结果决定来源。
internal static class MarketDailySource
{
    public static string Normalize(string? source)
    {
        var value = (source ?? "official").Trim().ToUpperInvariant();
        if (value.Length is < 1 or > 32 || value.Any(c => !(c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')))
            throw new InvalidDataException("数据源标识无效。");
        return value;
    }

    public static string ExchangeSource(string source, string exchange) => source switch
    {
        "OFFICIAL" => exchange + "_OFFICIAL",
        "TDX" => "TDX_DAILY",
        _ => source
    };
}
