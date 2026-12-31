using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Input;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

/// <summary>
/// 「成交趋势」页签：全市场逐日成交额/成交量。
/// 数据只经 IApiClient 取 GET /api/market/turnover（服务端聚合，客户端不再逐股拉取）。
/// 图表由 View 的 code-behind 订阅 TrendChanged 绘制，VM 不持有图表控件。
/// </summary>
public sealed class TurnoverViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private bool _initialized;
    private bool _suppress;
    private List<TurnoverPoint> _all = [];
    private List<TurnoverPoint> _chartPoints = [];
    private string _rangeMode = "近 60 日";
    private string _exchange = "全部";
    private string _summaryText = "加载中…";
    private string _hintText = "";
    private int _rowCount;
    private int _rangeStartYear = DateTime.Today.AddYears(-1).Year;
    private int _rangeStartMonth = DateTime.Today.Month;
    private int _rangeEndYear = DateTime.Today.Year;
    private int _rangeEndMonth = DateTime.Today.Month;
    private DateTime _appliedRangeStart = new(DateTime.Today.AddYears(-1).Year, DateTime.Today.Month, 1);
    private DateTime _appliedRangeEnd = new(DateTime.Today.Year, DateTime.Today.Month, DateTime.DaysInMonth(DateTime.Today.Year, DateTime.Today.Month));
    private string _rangeError = "";
    private TurnoverPoint? _selectedPoint;
    private string _detailText = DefaultDetailText;
    private string _hoverText = DefaultHoverText;

    private const string DefaultDetailText = "点击图表中的任意柱子，查看该交易日的日期、成交额、成交量与平均成交价。\n"
        + "也可以直接点下方逐日明细表的一行，图表会同步高亮对应柱子。";
    private const string DefaultHoverText = "悬停查看当日概要 · 点击柱子锁定明细";
    private static readonly string[] WeekNames = ["日", "一", "二", "三", "四", "五", "六"];

    public TurnoverViewModel(IApiClient api)
    {
        _api = api;
        LoadedCommand = new AsyncRelayCommand(_ => LoadAsync(), ex => ReportError(ex.Message));
        RefreshCommand = new AsyncRelayCommand(_ => LoadAsync(force: true), ex => ReportError(ex.Message));
        ApplyCustomRangeCommand = new RelayCommand(_ => ApplyCustomRange());
        // 参数是图表坐标 X（交易日在时间正序数组中的下标）；VM 不引用 ScottPlot。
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

    public string[] RangeModes { get; } = ["近 30 日", "近 60 日", "近 120 日", "全部", "自定义"];
    public string[] Exchanges { get; } = ["全部", "上交所", "深交所", "北交所"];

    public ObservableCollection<TurnoverPoint> Points { get; } = new();

    /// <summary>时间正序的图表数据（表格 Points 是倒序）。</summary>
    public IReadOnlyList<TurnoverPoint> ChartPoints => _chartPoints;

    /// <summary>当前锁定的交易日；与下方逐日明细表 SelectedItem 双向绑定。</summary>
    public TurnoverPoint? SelectedPoint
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

    /// <summary>左侧「选中交易日」详情卡文本。</summary>
    public string DetailText { get => _detailText; private set => SetField(ref _detailText, value); }

    /// <summary>悬停概要；未选中交易日时作为图表浮层内容。</summary>
    public string HoverText
    {
        get => _hoverText;
        private set
        {
            if (SetField(ref _hoverText, value)) OnPropertyChanged(nameof(BadgeText));
        }
    }

    /// <summary>
    /// 图表右上角浮层：一旦点击锁定某日，就始终显示该日概要（与左侧详情卡同源），
    /// 避免鼠标移动/窗口激活重发的 MouseMove 把浮层改成别的日期造成自相矛盾；
    /// 未锁定时才显示悬停预览。
    /// </summary>
    public string BadgeText => _selectedPoint is not null
        ? PointHeadline(_selectedPoint) : _hoverText;

    public string RangeMode
    {
        get => _rangeMode;
        set
        {
            if (!SetField(ref _rangeMode, value ?? "近 60 日")) return;
            OnPropertyChanged(nameof(IsCustomRange));
            RangeError = "";
            if (!_suppress) ApplyRange();
        }
    }

    public bool IsCustomRange => RangeMode == "自定义";
    public int[] RangeYears { get; } = Enumerable.Range(1990, DateTime.Today.Year - 1990 + 2).Reverse().ToArray();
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
    public bool HasLoaded => _initialized;

    public ICommand LoadedCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ApplyCustomRangeCommand { get; }
    public ICommand ChartClickCommand { get; }
    public ICommand ChartHoverCommand { get; }

    private async Task LoadAsync(bool force = false)
    {
        if (_initialized && !force) return;
        _initialized = true;
        IsBusy = true;
        SummaryText = "正在加载全市场成交趋势…";
        try
        {
            var result = await _api.GetTurnoverTrendAsync(exchange: ExchangeCode(_exchange));
            _all = result.Items ?? [];
            _rowCount = result.RowCount;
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
            "近 30 日" => 30,
            "近 60 日" => 60,
            "近 120 日" => 120,
            _ => int.MaxValue
        };
        var list = IsCustomRange
            ? _all.Where(p => p.TradeDate.Date >= _appliedRangeStart && p.TradeDate.Date <= _appliedRangeEnd).ToList()
            : take == int.MaxValue ? _all.ToList() : _all.TakeLast(take).ToList();
        _chartPoints = list;
        Points.Clear();
        for (var i = list.Count - 1; i >= 0; i--) Points.Add(list[i]);
        // 重建表格会先把 SelectedItem 清空，故在 Points 重建之后再按交易日恢复选中；
        // 该日已不在新区间时保持清空。此路径只改字段 + 通知，避免重复触发 SelectionChanged。
        _selectedPoint = keepDate.HasValue
            ? list.FirstOrDefault(p => p.TradeDate == keepDate.Value)
            : null;
        OnPropertyChanged(nameof(SelectedPoint));
        OnPropertyChanged(nameof(BadgeText));
        UpdateDetailText();

        if (list.Count == 0)
        {
            SummaryText = "当前筛选下暂无成交趋势数据。\n可切换交易所/区间，或点击「补采成交额」后刷新。\n"
                + "注：现有证券清单未包含北交所，选「北交所」为空属预期。";
            HintText = "可选择交易所汇总或通达信盘后包；两者的 A 股统计口径可能不同，均不含北交所。";
            TrendChanged?.Invoke();
            return;
        }

        var first = list[0];
        var last = list[^1];
        var avg = list.Average(p => p.AmountYi);
        var peak = list.OrderByDescending(p => p.AmountYi).First();
        var trough = list.Min(p => p.AmountYi);
        SummaryText =
            "区间 " + first.DateText + " ~ " + last.DateText + " · " + list.Count + " 个交易日\n"
            + "最新成交额 " + last.AmountText + " · 环比 " + last.AmountChgText + "\n"
            + "最新成交量 " + last.VolumeText + " · 环比 " + last.VolumeChgText + "\n"
            + "区间日均 " + avg.ToString("#,##0.00") + " 亿元\n"
            + "峰值 " + peak.AmountText + "（" + peak.DateText + "）\n"
            + "谷值 " + trough.ToString("#,##0.00") + " 亿元\n"
            + "最新日来源 " + last.DataSource;
        HintText = "新采数据：交易所汇总或通达信盘后包沪深 A 股合计，不含北交所；两者统计口径可能不同，汇总数据不提供成交量，显示为 —。"
            + "旧数据为逐股历史汇总，可能存在覆盖不完整；各日期的来源见明细。来源切换处不计算环比和 MA5。"
            + "悬停柱子高亮，点击锁定明细；左右拖动和滚轮调整日期范围。";
        TrendChanged?.Invoke();
    }

    /// <summary>把图表 X 坐标（时间正序下标）映射为当日数据；落在柱间隙时取最近的一根。</summary>
    private TurnoverPoint? Hit(double x)
    {
        if (_chartPoints.Count == 0 || double.IsNaN(x) || double.IsInfinity(x)) return null;
        var index = (int)Math.Round(x);
        if (index < 0 || index >= _chartPoints.Count || Math.Abs(x - index) > 0.5) return null;
        return _chartPoints[index];
    }

    /// <summary>鼠标离开图表时把浮层恢复为选中日概要（无选中则恢复默认提示）。</summary>
    public void ResetHover() =>
        HoverText = _selectedPoint is null ? DefaultHoverText : PointHeadline(_selectedPoint);

    /// <summary>悬停浮层用的一行概要：日期 + 成交额 + 成交量 + 平均成交价。</summary>
    private static string PointHeadline(TurnoverPoint p) =>
        p.DateText + "   额 " + p.AmountText + "   量 " + p.VolumeText + "   均价 " + p.AvgPriceText;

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
        text.Append("成交额  ").Append(p.AmountText).AppendLine();
        text.Append("              ").Append(p.Amount.ToString("#,##0")).Append(" 元").AppendLine();
        text.Append("成交量  ").Append(p.VolumeText).AppendLine();
        if (p.HasVolume) text.Append("              ").Append(p.Volume.ToString("#,##0")).Append(" 手").AppendLine();
        text.Append("平均成交价  ").Append(p.AvgPriceText).AppendLine();
        text.Append("额环比  ").Append(p.AmountChgText)
            .Append(" · 量环比  ").Append(p.VolumeChgText).AppendLine();
        text.Append("成交额 MA5  ").Append(p.AmountMa5.HasValue
            ? p.AmountMa5.Value.ToString("#,##0.00") + " 亿元" : "—").AppendLine();
        text.Append("数据来源  ").Append(p.DataSource).AppendLine();
        if (_chartPoints.Count > 0)
        {
            var rangeAvg = _chartPoints.Average(q => q.AmountYi);
            if (rangeAvg > 0)
                text.Append("相对区间日均  ")
                    .Append((p.AmountYi / rangeAvg * 100m).ToString("0.0")).Append("%");
        }
        DetailText = text.ToString().TrimEnd();
        HoverText = PointHeadline(p);
    }

    private static string ExchangeCode(string label) => label switch
    {
        "上交所" => "SSE",
        "深交所" => "SZSE",
        "北交所" => "BJE",
        _ => ""
    };
}
