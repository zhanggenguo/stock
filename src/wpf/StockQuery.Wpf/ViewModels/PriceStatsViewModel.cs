using System.Collections.ObjectModel;
using System.Windows.Input;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

/// <summary>
/// 股价统计页签：以交易日为单位展示全市场统计。
/// 数据全部经 IApiClient 取自 GET /api/market/status、/api/market/stats、/api/market/daily（ADR-001）；
/// 分布与榜单在客户端对当日明细做聚合，不改动 API。
/// </summary>
public sealed class PriceStatsViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private const int DailyLimit = 20000;   // API 端 clamp(1, 20000)，一个交易日约 5300 家
    private const int RankTake = 50;

    private bool _initialized;
    private bool _suppressDateChange;
    private MarketCollectionDay? _selectedDay;
    private string _rankMode = "涨幅榜";
    private string _summaryText = "加载中…";
    private string _rankHint = "";
    private List<PriceStatRow> _allRows = [];

    public PriceStatsViewModel(IApiClient api)
    {
        _api = api;
        LoadedCommand = new AsyncRelayCommand(_ => LoadAsync(), ex => ReportError(ex.Message));
        RefreshCommand = new AsyncRelayCommand(_ => RefreshAsync(), ex => ReportError(ex.Message));
        DateChangedCommand = new AsyncRelayCommand(_ => LoadDateAsync(), ex => ReportError(ex.Message));
    }

    public ObservableCollection<MarketCollectionDay> TradeDays { get; } = new();
    public ObservableCollection<PriceStatBucket> ChangeBuckets { get; } = new();
    public ObservableCollection<PriceStatBucket> CapBuckets { get; } = new();
    public ObservableCollection<PriceStatRow> RankRows { get; } = new();
    public string[] RankModes { get; } = ["涨幅榜", "跌幅榜", "市值榜", "成交额榜", "换手率榜"];

    public MarketCollectionDay? SelectedDay
    {
        get => _selectedDay;
        set
        {
            if (SetField(ref _selectedDay, value) && !_suppressDateChange)
                DateChangedCommand.Execute(null);
        }
    }

    public string RankMode
    {
        get => _rankMode;
        set { if (SetField(ref _rankMode, value)) RefreshRank(); }
    }

    public string SummaryText { get => _summaryText; private set => SetField(ref _summaryText, value); }
    public string RankHint { get => _rankHint; private set => SetField(ref _rankHint, value); }
    public bool HasTradeDays => TradeDays.Count > 0;

    public ICommand LoadedCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand DateChangedCommand { get; }

    private async Task LoadAsync()
    {
        if (_initialized) return;
        _initialized = true;
        await LoadDaysAsync();
        await LoadDateAsync();
    }

    private async Task RefreshAsync()
    {
        _initialized = true;
        await LoadDaysAsync();
        await LoadDateAsync();
    }

    private async Task LoadDaysAsync()
    {
        var days = await _api.GetMarketCollectionDaysAsync();
        var previous = _selectedDay?.TradeDate;
        _suppressDateChange = true;
        try
        {
            TradeDays.Clear();
            foreach (var d in days) TradeDays.Add(d);
            SelectedDay = TradeDays.FirstOrDefault(d => previous == null || d.TradeDate == previous)
                          ?? TradeDays.FirstOrDefault();
        }
        finally { _suppressDateChange = false; }
        OnPropertyChanged(nameof(HasTradeDays));
    }

    private async Task LoadDateAsync()
    {
        if (_selectedDay is null)
        {
            _allRows = [];
            ChangeBuckets.Clear();
            CapBuckets.Clear();
            RankRows.Clear();
            SummaryText = "暂无已入库的行情数据，请先在采集管理中执行股价采集。";
            RankHint = "";
            return;
        }

        IsBusy = true;
        var date = _selectedDay.TradeDate.ToString("yyyy-MM-dd");
        SummaryText = "正在加载 " + date + " 的行情统计…";
        try
        {
            var statsTask = _api.GetMarketStatsAsync(date);
            var rowsTask = _api.GetMarketDailyRangeAsync(date, date, DailyLimit);
            await Task.WhenAll(statsTask, rowsTask);
            var stats = statsTask.Result;
            var rows = rowsTask.Result.Where(r => r.TradeDate.ToString("yyyy-MM-dd") == date).ToList();

            _allRows = rows.Select(r => new PriceStatRow
            {
                CompanyId = r.CompanyId,
                Close = r.Close,
                PctChange = r.PctChange,
                TotalMarketCapYi = r.TotalMarketCap / 100000000m,
                AmountYi = r.Amount / 100000000m,
                TurnoverRate = r.TurnoverRate
            }).ToList();

            BuildSummary(stats, rows, date);
            BuildChangeBuckets(rows);
            BuildCapBuckets(rows);
            RefreshRank();
            ErrorText = "";
        }
        finally { IsBusy = false; }
    }

    private void BuildSummary(MarketStats stats, List<MarketHistory> rows, string date)
    {
        var up = rows.Count(r => r.PctChange is > 0);
        var flat = rows.Count(r => r.PctChange == 0);
        var down = rows.Count(r => r.PctChange is < 0);
        var withChange = rows.Where(r => r.PctChange.HasValue).ToList();
        var avg = withChange.Count > 0 ? withChange.Average(r => r.PctChange!.Value) : 0m;
        var amount = rows.Where(r => r.Amount.HasValue).Sum(r => r.Amount!.Value);

        static string Yi(decimal? v) => v.HasValue
            ? "¥" + (v.Value / 100000000m).ToString("#,##0.00") + " 亿" : "—";

        SummaryText =
            "行情日 " + date + " · 覆盖 " + stats.Companies.ToString("#,##0") + " 家\n"
            + "总市值 " + Yi(stats.TotalMarketCap) + "\n"
            + "流通市值 " + Yi(stats.FloatMarketCap) + "\n"
            + "市值中位数 " + Yi(stats.MedianMarketCap) + "\n"
            + "成交额合计 " + Yi(amount) + "\n"
            + "平均涨跌幅 " + (avg > 0 ? "+" : "") + avg.ToString("0.00") + "%\n"
            + "上涨 " + up.ToString("#,##0") + " 家 · 平盘 " + flat.ToString("#,##0")
            + " 家 · 下跌 " + down.ToString("#,##0") + " 家";
    }

    private void BuildChangeBuckets(List<MarketHistory> rows)
    {
        var total = rows.Count;
        ChangeBuckets.Clear();
        AddBucket(ChangeBuckets, "涨停 (≥9.9%)", rows.Count(r => r.PctChange >= 9.9m), total);
        AddBucket(ChangeBuckets, "上涨 (0~9.9%)", rows.Count(r => r.PctChange is > 0 and < 9.9m), total);
        AddBucket(ChangeBuckets, "平盘", rows.Count(r => r.PctChange == 0), total);
        AddBucket(ChangeBuckets, "下跌 (-9.9~0%)", rows.Count(r => r.PctChange is < 0 and > -9.9m), total);
        AddBucket(ChangeBuckets, "跌停 (≤-9.9%)", rows.Count(r => r.PctChange <= -9.9m), total);
        AddBucket(ChangeBuckets, "停牌/无涨跌幅", rows.Count(r => !r.PctChange.HasValue), total);
    }

    private void BuildCapBuckets(List<MarketHistory> rows)
    {
        var total = rows.Count;
        decimal Yi(MarketHistory r) => r.TotalMarketCap / 100000000m;
        CapBuckets.Clear();
        AddBucket(CapBuckets, "< 50 亿", rows.Count(r => Yi(r) < 50m), total);
        AddBucket(CapBuckets, "50 ~ 100 亿", rows.Count(r => Yi(r) >= 50m && Yi(r) < 100m), total);
        AddBucket(CapBuckets, "100 ~ 500 亿", rows.Count(r => Yi(r) >= 100m && Yi(r) < 500m), total);
        AddBucket(CapBuckets, "500 ~ 1000 亿", rows.Count(r => Yi(r) >= 500m && Yi(r) < 1000m), total);
        AddBucket(CapBuckets, "≥ 1000 亿", rows.Count(r => Yi(r) >= 1000m), total);
    }

    private static void AddBucket(ObservableCollection<PriceStatBucket> target, string label, int count, int total) =>
        target.Add(new PriceStatBucket
        {
            Label = label,
            Count = count,
            PercentText = total > 0 ? (count * 100m / total).ToString("0.00") + "%" : "0.00%"
        });

    private void RefreshRank()
    {
        IEnumerable<PriceStatRow> ordered = RankMode switch
        {
            "跌幅榜" => _allRows.OrderBy(r => r.PctChange ?? decimal.MaxValue),
            "市值榜" => _allRows.OrderByDescending(r => r.TotalMarketCapYi),
            "成交额榜" => _allRows.OrderByDescending(r => r.AmountYi ?? 0m),
            "换手率榜" => _allRows.OrderByDescending(r => r.TurnoverRate ?? 0m),
            _ => _allRows.OrderByDescending(r => r.PctChange ?? decimal.MinValue)
        };
        var page = ordered.Take(RankTake).ToList();
        RankRows.Clear();
        foreach (var r in page) RankRows.Add(r);
        RankHint = RankMode + " · TOP " + page.Count + " / 当日 " + _allRows.Count.ToString("#,##0") + " 家"
            + "（数值列可点表头排序）";
    }
}
