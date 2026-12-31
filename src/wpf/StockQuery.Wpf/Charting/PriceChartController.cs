using ScottPlot;
using ScottPlot.Plottables;
using ScottPlot.TickGenerators;

namespace StockQuery.Wpf.Charting;

/// <summary>
/// 历史股价图表控制器。纯 C#，不依赖任何 Window 控件，
/// 通过 IChartHost 与 WpfPlot 交互，便于测试。
/// 逻辑逐行移植自 WinForms DetailForm 的 DrawMarketChart 等图表方法。
/// </summary>
public sealed class PriceChartController
{
    private readonly IChartHost _host;
    private readonly HorizontalDataBoundary _boundary = new();
    private List<MarketHistory> _rows = new();
    private Scatter? _pricePlot;
    private BarPlot? _volumePlot;
    private double _lastTickLeft = double.NaN;
    private double _lastTickRight = double.NaN;

    public PriceChartController(IChartHost host)
    {
        _host = host;
        _host.Plot.Axes.Rules.Add(_boundary);
        SetupPlot();
    }

    private void SetupPlot()
    {
        _host.Plot.Title("历史收盘价走势");
        _host.Plot.YLabel("收盘价(元)");
        _host.Plot.Axes.Right.Label.Text = "成交量(手)";
        _host.Plot.Font.Automatic();
    }

    /// <summary>API 按交易日倒序返回，这里反转为时间正序后绘图。</summary>
    public void Load(IEnumerable<MarketHistory> apiRows)
    {
        _rows = apiRows
            .Where(r => r.TradeDate != default)
            .Reverse()
            .ToList();
        _lastTickLeft = _lastTickRight = double.NaN;
        _boundary.SetCount(_rows.Count);
        Draw();
    }

    private void Draw()
    {
        _host.Plot.Clear();
        SetupPlot();
        if (_rows.Count == 0)
        {
            _host.RefreshChart();
            return;
        }

        var xs = new double[_rows.Count];
        var prices = new double[_rows.Count];
        var bars = new List<Bar>();
        for (int i = 0; i < _rows.Count; i++)
        {
            MarketHistory row = _rows[i];
            xs[i] = i;
            prices[i] = (double)row.Close;
            if (row.Volume.HasValue)
                bars.Add(new Bar { Position = i, Value = (double)row.Volume.Value, FillColor = ScottPlot.Color.FromHex("#B0C4D5") });
        }

        if (bars.Count > 0)
        {
            _volumePlot = _host.Plot.Add.Bars(bars);
            _volumePlot.Axes.YAxis = _host.Plot.Axes.Right;
        }
        else _volumePlot = null;

        _pricePlot = _host.Plot.Add.Scatter(xs, prices);
        _pricePlot.Color = ScottPlot.Colors.DodgerBlue;
        _pricePlot.LineWidth = 2;
        _pricePlot.MarkerSize = 4;

        _host.Plot.Axes.AutoScale();
        _host.Plot.Axes.SetLimitsX(-0.5, _rows.Count - 0.5);
        SetVolumeAxisRange();
        UpdateDateTicks(force: true);
        _host.RefreshChart();
    }

    private void SetVolumeAxisRange()
    {
        double max = 0;
        foreach (MarketHistory row in _rows)
            if (row.Volume.HasValue) max = Math.Max(max, (double)row.Volume.Value);
        _host.Plot.Axes.SetLimitsY(0, max > 0 ? max * 1.1 : 1, _host.Plot.Axes.Right);
    }

    /// <summary>按可视范围重建约 10 个 MM-dd 日期刻度，L/R 未变则跳过。</summary>
    public void UpdateDateTicks(bool force = false)
    {
        if (_rows.Count == 0) return;
        var limits = _host.Plot.Axes.GetLimits();
        if (!force && limits.Left == _lastTickLeft && limits.Right == _lastTickRight) return;
        _lastTickLeft = limits.Left;
        _lastTickRight = limits.Right;
        int first = Math.Max(0, (int)Math.Ceiling(limits.Left));
        int last = Math.Min(_rows.Count - 1, (int)Math.Floor(limits.Right));
        if (last < first) return;
        var ticks = new List<Tick>();
        int step = Math.Max(1, (int)Math.Ceiling((last - first + 1) / 10.0));
        for (int i = first; i <= last; i += step)
            ticks.Add(new Tick(i, _rows[i].TradeDate.ToString("MM-dd")));
        _host.Plot.Axes.Bottom.TickGenerator = new NumericManual(ticks.ToArray());
        _host.RefreshChart();
    }

    /// <summary>系列可见性：价格曲线 / 成交量柱 / 右轴。</summary>
    public void UpdateSeriesVisibility(bool showPrice, bool showVolume)
    {
        if (_pricePlot != null) _pricePlot.IsVisible = showPrice;
        if (_volumePlot != null) _volumePlot.IsVisible = showVolume;
        _host.Plot.Axes.Right.IsVisible = showVolume;
        _host.RefreshChart();
    }

    /// <summary>取消自定义价格轴：恢复自动刻度与范围。</summary>
    public void ResetPriceAxis()
    {
        _host.Plot.Axes.Left.TickGenerator = new NumericAutomatic();
        _host.Plot.Axes.AutoScale();
        SetVolumeAxisRange();
        UpdateDateTicks(force: true);
        _host.RefreshChart();
    }

    /// <summary>应用自定义价格轴。参数校验失败返回 false，由 ViewModel 弹提示。</summary>
    public bool ApplyPriceAxis(double min, double max, double interval)
    {
        if (min >= max || interval <= 0 || (max - min) / interval > 100)
            return false;
        _host.Plot.Axes.Left.TickGenerator = new NumericFixedInterval(interval);
        _host.Plot.Axes.SetLimitsY(min, max);
        _host.RefreshChart();
        return true;
    }

    /// <summary>悬停取值：pixel 已由 View 按 DisplayScale 换算。返回 null 表示未命中数据点。</summary>
    public MarketHistory? HitTest(Pixel pixel)
    {
        if (_rows.Count == 0) return null;
        Coordinates coordinates = _host.Plot.GetCoordinates(pixel);
        int index = (int)Math.Round(coordinates.X);
        if (index < 0 || index >= _rows.Count || Math.Abs(coordinates.X - index) > 0.5)
            return null;
        return _rows[index];
    }

    public static string HoverText(MarketHistory row) =>
        string.Format("{0:yyyy-MM-dd}  收盘价：{1:N2} 元  成交量：{2}", row.TradeDate,
            row.Close, row.Volume.HasValue ? row.Volume.Value.ToString("N0") + " 手" : "无数据");

    public const string DefaultHoverText = "鼠标指向图表查看交易数据";
}
