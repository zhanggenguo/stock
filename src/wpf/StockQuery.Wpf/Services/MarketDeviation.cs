using System.Globalization;

namespace StockQuery.Wpf.Services;

public enum TurnoverSourceKind
{
    Unknown,
    Official,
    Tdx,
    Mixed,
    Stock
}

public sealed record MarketDeviationPoint(DateOnly Date, decimal? TurnoverChangePct,
    decimal? RatioChangePct, TurnoverSourceKind Source, bool DifferentSource)
{
    public decimal? DeviationPoints => TurnoverChangePct - RatioChangePct;
}

public sealed record MarketDeviationSeries(DateOnly BaseDate, DateOnly RequestedEndDate,
    TurnoverSourceKind BaseSource, IReadOnlyList<MarketDeviationPoint> Points)
{
    public DateOnly ActualEndDate => Points[^1].Date;
}

public static class MarketDeviation
{
    public static MarketDeviationSeries? Calculate(DateOnly baseDate, DateOnly endDate,
        IEnumerable<MarketStatisticsPoint> items)
    {
        var rows = new SortedDictionary<DateOnly, MarketStatisticsPoint>();
        foreach (var item in items)
        {
            if (DateOnly.TryParseExact(item.TradeDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) && date >= baseDate && date <= endDate)
                rows[date] = item;
        }

        if (!rows.TryGetValue(baseDate, out var baseline)
            || baseline.TurnoverAmount is not > 0m || baseline.TurnoverToCapPct is not > 0m)
            return null;

        var baseSource = GetSource(baseline.TurnoverSource);
        var points = new List<MarketDeviationPoint>(rows.Count);
        int lastValidIndex = 0;
        foreach (var (date, item) in rows)
        {
            var source = GetSource(item.TurnoverSource);
            bool differentSource = source != TurnoverSourceKind.Unknown && baseSource != TurnoverSourceKind.Unknown
                && source != baseSource;
            decimal? turnoverChange = item.TurnoverAmount is decimal amount
                ? ChangePct(amount, baseline.TurnoverAmount.Value) : null;
            decimal? ratioChange = item.TurnoverToCapPct is decimal ratio
                ? ChangePct(ratio, baseline.TurnoverToCapPct.Value) : null;
            if (turnoverChange.HasValue || ratioChange.HasValue)
            {
                lastValidIndex = points.Count;
                points.Add(new(date, turnoverChange, ratioChange, source, differentSource));
            }
            else
            {
                points.Add(new(date, null, null, source, differentSource));
            }
        }

        // Keep internal gaps and omit empty slots after the last calculable trading day.
        points.RemoveRange(lastValidIndex + 1, points.Count - lastValidIndex - 1);
        return new(baseDate, endDate, baseSource, points);
    }

    public static string SourceName(TurnoverSourceKind source) => source switch
    {
        TurnoverSourceKind.Official => "交易所",
        TurnoverSourceKind.Tdx => "通达信",
        TurnoverSourceKind.Mixed => "交易所与通达信",
        TurnoverSourceKind.Stock => "逐股汇总",
        _ => "来源未知"
    };

    private static TurnoverSourceKind GetSource(string? source) => source switch
    {
        "OFFICIAL" => TurnoverSourceKind.Official,
        "TDX" => TurnoverSourceKind.Tdx,
        "MIXED" => TurnoverSourceKind.Mixed,
        "STOCK" => TurnoverSourceKind.Stock,
        _ => TurnoverSourceKind.Unknown
    };

    private static decimal ChangePct(decimal value, decimal baseline) => (value / baseline - 1m) * 100m;
}
