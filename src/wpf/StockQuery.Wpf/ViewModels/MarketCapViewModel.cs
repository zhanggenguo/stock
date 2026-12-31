using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Input;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

/// <summary>
/// 「总市值趋势」页签：直接读取沪深交易所官方每日 A 股总市值/流通市值，不按个股逐日汇总。
/// 数据经 IApiClient 取 GET /api/market/cap-trend；图表由 View 的 code-behind 订阅 TrendChanged 绘制。
/// </summary>
public sealed class MarketCapViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private bool _initialized;
    private bool _suppress;
    private List<MarketCapPoint> _all = [];
    private List<MarketCapPoint> _chartPoints = [];
    private string _rangeMode = "近 120 日";
    private string _exchange = "全部";
    private string _summaryText = "加载中…";
    private string _hintText = "";
    private string _collectStatusText = "";
    private bool _collecting;
    private DateTime _collectStartDate = new(2020, 1, 1);
    private DateTime _collectEndDate = DateTime.Today;
    private int _rangeStartYear = DateTime.Today.AddYears(-1).Year;
    private int _rangeStartMonth = DateTime.Today.Month;
    private int _rangeEndYear = DateTime.Today.Year;
    private int _rangeEndMonth = DateTime.Today.Month;
    private DateTime _appliedRangeStart = new(DateTime.Today.AddYears(-1).Year, DateTime.Today.Month, 1);
    private DateTime _appliedRangeEnd = new(DateTime.Today.Year, DateTime.Today.Month, DateTime.DaysInMonth(DateTime.Today.Year, DateTime.Today.Month));
    private string _rangeError = "";
    private MarketCapPoint? _selectedPoint;
    private string _detailText = DefaultDetailText;
    private string _hoverText = DefaultHoverText;

    private const string DefaultDetailText = "点击图表中的任意柱子，查看该交易日的日期、总市值、流通市值、上市家数与平均市盈率。\n"
        + "也可以直接点下方逐日明细表的一行，图表会同步高亮对应柱子。";
    private const string DefaultHoverText = "悬停查看当日概要 · 点击柱子锁定明细";
    private static readonly string[] WeekNames = ["日", "一", "二", "三", "四", "五", "六"];

    public MarketCapViewModel(IApiClient api)
    {
        _api = api;
        LoadedCommand = new AsyncRelayCommand(_ => LoadAsync(), ex => ReportError(ex.Message));
        RefreshCommand = new AsyncRelayCommand(_ => LoadAsync(force: true), ex => ReportError(ex.Message));
        CollectCommand = new AsyncRelayCommand(_ => CollectAsync(), ex => ReportError(ex.Message));
        ApplyCustomRangeCommand = new RelayCommand(_ => ApplyCustomRange());
        ChartClickCommand = new RelayCommand(p =>
        {
            if (p is double x) SelectedPoint = Hit(x);
        });
        ChartHoverCommand = new RelayCommand(p =>
        {
            var row = p is double x ? Hit(x) : null;
            HoverText = row is null ? DefaultHoverText : PointHeadline(row);
        });
    }

    /// <summary>趋势数据更新后触发；View 据此重绘 ScottPlot 图表。</summary>
    public event Action? TrendChanged;

    /// <summary>选中交易日变化后触发；View 据此高亮柱子并滚动明细表。</summary>
    public event Action? SelectionChanged;

    public string[] RangeModes { get; } = ["近 60 日", "近 120 日", "近 1 年", "全部", "自定义"];
    public string[] Exchanges { get; } = ["全部", "上交所", "深交所"];

    public ObservableCollection<MarketCapPoint> Points { get; } = new();

    /// <summary>时间正序的图表数据（表格 Points 是倒序）。</summary>
    public IReadOnlyList<MarketCapPoint> ChartPoints => _chartPoints;

    /// <summary>当前锁定的交易日；与下方逐日明细表 SelectedItem 双向绑定。</summary>
    public MarketCapPoint? SelectedPoint
    {
        get => _selectedPoint;
        set
        {
            if (!SetField(ref _selectedPoint, value)) return;
            UpdateDetailText();
            OnPropertyChanged(nameof(BadgeText));
            SelectionChanged?.Invoke();
        }
    }

    public string DetailText { get => _detailText; private set => SetField(ref _detailText, value); }

    public string HoverText
    {
        get => _hoverText;
        private set
        {
            if (SetField(ref _hoverText, value)) OnPropertyChanged(nameof(BadgeText));
        }
    }

    /// <summary>一旦点击锁定某日，浮层始终显示该日概要，避免鼠标移动造成自相矛盾。</summary>
    public string BadgeText => _selectedPoint is not null
        ? PointHeadline(_selectedPoint) : _hoverText;

    public string RangeMode
    {
        get => _rangeMode;
        set
        {
            if (!SetField(ref _rangeMode, value ?? "近 120 日")) return;
            OnPropertyChanged(nameof(IsCustomRange));
            RangeError = "";
            if (!_suppress) ApplyRange();
        }
    }

    public bool IsCustomRange => RangeMode == "自定义";
    public int[] RangeYears { get; } = Enumerable.Range(2000, DateTime.Today.Year - 2000 + 2).Reverse().ToArray();
    public int[] RangeMonths { get; } = Enumerable.Range(1, 12).ToArray();
    public int RangeStartYear { get => _rangeStartYear; set => SetField(ref _rangeStartYear, value); }
    public int RangeStartMonth { get => _rangeStartMonth; set => SetField(ref _rangeStartMonth, value); }
    public int RangeEndYear { get => _rangeEndYear; set => SetField(ref _rangeEndYear, value); }
    public int RangeEndMonth { get => _rangeEndMonth; set => SetField(ref _rangeEndMonth, value); }
    public string RangeError { get => _rangeError; private set => SetField(ref _rangeError, value); }

    public string Exchange
    {
        get => _exchange;
        set
        {
            if (!SetField(ref _exchange, value ?? "全部") || _suppress) return;
            _ = LoadAsync(force: true);
        }
    }

    public string SummaryText { get => _summaryText; private set => SetField(ref _summaryText, value); }
    public string HintText { get => _hintText; private set => SetField(ref _hintText, value); }
    public string CollectStatusText { get => _collectStatusText; private set => SetField(ref _collectStatusText, value); }
    public bool Collecting { get => _collecting; private set => SetField(ref _collecting, value); }
    public DateTime CollectStartDate { get => _collectStartDate; set => SetField(ref _collectStartDate, value); }
    public DateTime CollectEndDate { get => _collectEndDate; set => SetField(ref _collectEndDate, value); }

    public ICommand LoadedCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand CollectCommand { get; }
    public ICommand ApplyCustomRangeCommand { get; }
    public ICommand ChartClickCommand { get; }
    public ICommand ChartHoverCommand { get; }

    private async Task LoadAsync(bool force = false)
    {
        if (_initialized && !force) return;
        _initialized = true;
        IsBusy = true;
        SummaryText = "正在加载交易所官方总市值趋势…";
        try
        {
            var result = await _api.GetMarketCapTrendAsync(exchange: ExchangeCode(_exchange));
            _all = result.Items ?? [];
            _suppress = true;
            try { ApplyRange(); }
            finally { _suppress = false; }
            ErrorText = "";
        }
        finally { IsBusy = false; }
    }

    private void ApplyCustomRange()
    {
        if (!RangeYears.Contains(RangeStartYear) || !RangeYears.Contains(RangeEndYear) ||
            !RangeMonths.Contains(RangeStartMonth) || !RangeMonths.Contains(RangeEndMonth) ||
            (RangeStartYear, RangeStartMonth).CompareTo((RangeEndYear, RangeEndMonth)) > 0)
        {
            RangeError = "请选择有效的起止月份，且开始月份不能晚于结束月份。";
            return;
        }
        _appliedRangeStart = new DateTime(RangeStartYear, RangeStartMonth, 1);
        _appliedRangeEnd = new DateTime(RangeEndYear, RangeEndMonth, DateTime.DaysInMonth(RangeEndYear, RangeEndMonth));
        RangeError = "";
        ApplyRange();
    }

    private void ApplyRange()
    {
        var keepDate = _selectedPoint?.TradeDate;
        var take = _rangeMode switch
        {
            "近 60 日" => 60,
            "近 120 日" => 120,
            "近 1 年" => 250,
            _ => int.MaxValue
        };
        var list = IsCustomRange
            ? _all.Where(p => p.TradeDate.Date >= _appliedRangeStart && p.TradeDate.Date <= _appliedRangeEnd).ToList()
            : take == int.MaxValue ? _all.ToList() : _all.TakeLast(take).ToList();
        _chartPoints = list;
        Points.Clear();
        for (var i = list.Count - 1; i >= 0; i--) Points.Add(list[i]);
        _selectedPoint = keepDate.HasValue
            ? list.FirstOrDefault(p => p.TradeDate == keepDate.Value)
            : null;
        OnPropertyChanged(nameof(SelectedPoint));
        OnPropertyChanged(nameof(BadgeText));
        UpdateDetailText();

        if (list.Count == 0)
        {
            SummaryText = "当前筛选下暂无官方总市值数据。\n可切换交易所/区间，或点击「补采总市值」后刷新。";
            HintText = "数据直接来自沪深交易所每日官方 A 股汇总，不含北交所与 B 股。";
            TrendChanged?.Invoke();
            return;
        }

        var first = list[0];
        var last = list[^1];
        var avg = list.Average(p => p.TotalWanYi);
        var peak = list.OrderByDescending(p => p.TotalWanYi).First();
        var trough = list.OrderBy(p => p.TotalWanYi).First();
        SummaryText =
            "区间 " + first.DateText + " ~ " + last.DateText + " · " + list.Count + " 个交易日\n"
            + "最新总市值 " + last.TotalWanYiText + " · 环比 " + last.TotalChgText + "\n"
            + "最新流通市值 " + last.FloatWanYiText + "\n"
            + "区间日均 " + avg.ToString("#,##0.00") + " 万亿\n"
            + "峰值 " + peak.TotalWanYiText + "（" + peak.DateText + "）\n"
            + "谷值 " + trough.TotalWanYiText + "（" + trough.DateText + "）\n"
            + "区间变化 " + (((last.TotalCap - first.TotalCap) / first.TotalCap * 100m).ToString("+0.00;-0.00") + "%")
            + " · 上市 " + last.ListedText;
        HintText = "口径：沪深交易所官方公布的 A 股总市值与流通市值（上交所每日概况 + 深交所证券类别统计，"
            + "不含 B 股与北交所），直接采集官方汇总，非个股逐日估算。悬停高亮，点击柱子锁定当日明细；左右拖动和滚轮调整日期范围。";
        TrendChanged?.Invoke();
    }

    private MarketCapPoint? Hit(double x)
    {
        if (_chartPoints.Count == 0 || double.IsNaN(x) || double.IsInfinity(x)) return null;
        var index = (int)Math.Round(x);
        if (index < 0 || index >= _chartPoints.Count || Math.Abs(x - index) > 0.5) return null;
        return _chartPoints[index];
    }

    public void ResetHover() =>
        HoverText = _selectedPoint is null ? DefaultHoverText : PointHeadline(_selectedPoint);

    private static string PointHeadline(MarketCapPoint p) =>
        p.DateText + "   总市值 " + p.TotalWanYiText + "   流通 " + p.FloatWanYiText;

    private void UpdateDetailText()
    {
        var p = _selectedPoint;
        if (p is null)
        {
            DetailText = DefaultDetailText;
            HoverText = DefaultHoverText;
            return;
        }
        var text = new StringBuilder();
        text.Append("交易日  ").Append(p.DateText)
            .Append("（周").Append(WeekNames[(int)p.TradeDate.DayOfWeek])
            .Append("）· ").Append(_exchange).AppendLine();
        text.Append("总市值  ").Append(p.TotalWanYiText).AppendLine();
        text.Append("              ").Append(p.TotalYi.ToString("#,##0.00")).Append(" 亿元").AppendLine();
        text.Append("流通市值  ").Append(p.FloatWanYiText).AppendLine();
        text.Append("环比  ").Append(p.TotalChgText)
            .Append(" · MA5  ").Append(p.TotalMa5.HasValue
                ? p.TotalMa5.Value.ToString("#,##0.00") + " 万亿" : "—").AppendLine();
        text.Append("上交所  ").Append(p.SseTotalWanYi.HasValue
            ? p.SseTotalWanYi.Value.ToString("#,##0.00") + " 万亿" : "—").AppendLine();
        text.Append("深交所  ").Append(p.SzseTotalWanYi.HasValue
            ? p.SzseTotalWanYi.Value.ToString("#,##0.00") + " 万亿" : "—").AppendLine();
        text.Append("上市家数  ").Append(p.ListedText).AppendLine();
        text.Append("平均市盈率  ").Append(p.AvgPeText).AppendLine();
        if (_chartPoints.Count > 0)
        {
            var rangeAvg = _chartPoints.Average(q => q.TotalWanYi);
            if (rangeAvg > 0)
                text.Append("相对区间日均  ")
                    .Append((p.TotalWanYi / rangeAvg * 100m).ToString("0.0")).Append("%");
        }
        DetailText = text.ToString().TrimEnd();
        HoverText = PointHeadline(p);
    }

    private async Task CollectAsync()
    {
        if (Collecting) return;
        if (CollectStartDate.Date > CollectEndDate.Date || CollectEndDate.Date > DateTime.Today)
        {
            CollectStatusText = "采集日期无效，请检查起止日期。";
            return;
        }
        var start = CollectStartDate.Date;
        var end = CollectEndDate.Date;
        Collecting = true;
        CollectStatusText = "正在提交官方总市值采集任务…";
        try
        {
            await _api.StartCollectionAsync("marketcap", start, end, 0.5);
            while (true)
            {
                await Task.Delay(3000);
                var jobs = await _api.GetCollectionJobsAsync("marketcap");
                var job = jobs.FirstOrDefault();
                if (job is null) break;
                var status = job.Status;
                CollectStatusText = "任务 " + job.Id + " · " + job.Stage + " · "
                    + (job.ProgressDone?.ToString("#,##0") ?? "0") + "/"
                    + (job.ProgressTotal?.ToString("#,##0") ?? "?")
                    + "（" + (job.ProgressPercent?.ToString() ?? "0") + "%）· " + (job.Message ?? status);
                if (status is "success" or "partial" or "failed" or "interrupted")
                {
                    if (status is "success" or "partial")
                    {
                        await LoadAsync(force: true);
                        CollectStatusText += " → 已刷新趋势";
                    }
                    break;
                }
            }
        }
        finally { Collecting = false; }
    }

    private static string ExchangeCode(string label) => label switch
    {
        "上交所" => "SSE",
        "深交所" => "SZSE",
        _ => ""
    };
}
