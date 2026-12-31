using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ScottPlot;
using ScottPlot.TickGenerators;
using ScottPlot.WPF;
using StockQuery.Wpf.Charting;
using StockQuery.Wpf.Services;
using StockQuery.Wpf.ViewModels;
using Line = System.Windows.Shapes.Line;

namespace StockQuery.Wpf.Views;

public partial class MarketStatisticsView : UserControl
{
    private const decimal YuanPerTrillion = 1_000_000_000_000m;
    private readonly TrendChart[] _charts;
    private MarketStatisticsViewModel? _vm;
    private int _hoverIndex = -1;
    public event Action<DateOnly>? AnalyzeDeviationRequested;

    public MarketStatisticsView()
    {
        InitializeComponent();
        _charts = [new(CapPlot, CapGuide), new(TurnoverPlot, TurnoverGuide), new(RatioPlot, RatioGuide)];
        foreach (var chart in _charts)
        {
            AttachDeviationMenu(chart);
            ChartWheelZoom.Attach(chart.Host, afterZoom: zoomX =>
            {
                HideReadout();
                if (zoomX && _vm is not null)
                    ChartWheelZoom.UpdateIndexTicks(chart.Host.Plot, chart.FirstIndex, chart.LastIndex,
                        i => _vm.Points[i].TradeDate);
            }, canZoom: () => chart.LastIndex >= chart.FirstIndex);
        }
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        DataContextChanged += (_, _) => { if (IsLoaded) { Detach(); Attach(); } };
    }

    private void AttachDeviationMenu(TrendChart chart)
    {
        ContextMenuItem? menuItem = null;
        chart.Host.PreviewMouseRightButtonDown += (_, e) =>
        {
            var menu = chart.Host.Menu;
            if (menuItem is { } previous) menu.ContextMenuItems.Remove(previous);
            menuItem = null;
            if (_vm is null || chart.LastIndex < chart.FirstIndex) return;

            var point = e.GetPosition(chart.Host);
            double scale = chart.Host.DisplayScale;
            var pixel = new Pixel((float)(point.X * scale), (float)(point.Y * scale));
            if (!chart.Host.Plot.LastRender.DataRect.Contains(pixel.X, pixel.Y)) return;
            double x = chart.Host.Plot.GetCoordinates(pixel).X;
            if (!double.IsFinite(x)) return;
            int index = Math.Clamp((int)Math.Round(x), chart.FirstIndex, chart.LastIndex);
            if (index >= _vm.Points.Count || !DateOnly.TryParseExact(_vm.Points[index].TradeDate,
                "yyyy-MM-dd", out var date)) return;

            // 保存右键时定位的交易日，菜单打开后鼠标移动不会改变基准日。
            menu.Add("分析偏离度", _ => AnalyzeDeviationRequested?.Invoke(date));
            menuItem = menu.ContextMenuItems[^1];
        };
    }

    private void Attach()
    {
        if (DataContext is not MarketStatisticsViewModel vm || ReferenceEquals(vm, _vm)) return;
        _vm = vm;
        vm.PointsChanged += Render;
        Render();
    }

    private void Detach()
    {
        if (_vm is not null) _vm.PointsChanged -= Render;
        _vm = null;
        HideReadout();
    }

    private void Render()
    {
        HideReadout();
        var rows = _vm?.Points ?? [];
        Draw(_charts[0], rows, ("#1677ED", row => row.TotalCap / YuanPerTrillion),
            ("#51ACEA", row => row.FloatCap / YuanPerTrillion));
        Draw(_charts[1], rows, ("#8864DF", row => row.TurnoverAmount / YuanPerTrillion));
        Draw(_charts[2], rows, ("#00A875", row => row.TurnoverToCapPct));
    }

    private static void Draw(TrendChart chart, IReadOnlyList<MarketStatisticsPoint> rows,
        params (string Color, Func<MarketStatisticsPoint, decimal?> Value)[] series)
    {
        var plot = chart.Host.Plot;
        plot.Clear();
        plot.Title("");
        plot.Font.Automatic();

        int first = rows.Count;
        int last = -1;
        foreach (var (hex, value) in series)
        {
            var xs = new List<double>();
            var ys = new List<double>();
            void AddSegment()
            {
                if (xs.Count == 0) return;
                var line = plot.Add.Scatter(xs.ToArray(), ys.ToArray());
                line.Color = Color.FromHex(hex);
                line.LineWidth = 2;
                line.MarkerSize = xs.Count == 1 ? 4 : 0;
                xs.Clear();
                ys.Clear();
            }

            for (int i = 0; i < rows.Count; i++)
            {
                if (value(rows[i]) is decimal amount)
                {
                    first = Math.Min(first, i);
                    last = Math.Max(last, i);
                    xs.Add(i);
                    ys.Add((double)amount);
                }
                else
                {
                    AddSegment();
                }
            }
            AddSegment();
        }

        chart.FirstIndex = first;
        chart.LastIndex = last;
        chart.Boundary.SetRange(first, last);
        if (last < first)
        {
            plot.Title("所选区间暂无数据");
            plot.Axes.Bottom.TickGenerator = new NumericManual();
        }
        else
        {
            var ticks = new List<Tick>();
            int step = Math.Max(1, (int)Math.Ceiling((last - first + 1) / 7.0));
            for (int i = first; i <= last; i += step)
            {
                var date = rows[i].TradeDate;
                ticks.Add(new Tick(i, date.Length >= 7 ? date[..7] : date));
            }
            plot.Axes.Bottom.TickGenerator = new NumericManual(ticks.ToArray());
            plot.Axes.AutoScale();
            plot.Axes.SetLimitsX(first - 0.5, last + 0.5);
        }
        chart.Host.Refresh();
    }

    private void PlotMouseMove(object sender, MouseEventArgs e)
    {
        if (_vm is null || sender is not WpfPlot host || e.LeftButton == MouseButtonState.Pressed
            || e.RightButton == MouseButtonState.Pressed || e.MiddleButton == MouseButtonState.Pressed)
        {
            HideReadout();
            return;
        }

        var chart = _charts.First(item => item.Host == host);
        var mouse = e.GetPosition(host);
        double scale = host.DisplayScale;
        var pixel = new Pixel((float)(mouse.X * scale), (float)(mouse.Y * scale));
        if (chart.LastIndex < chart.FirstIndex || !host.Plot.LastRender.DataRect.Contains(pixel.X, pixel.Y))
        {
            HideReadout();
            return;
        }

        double x = host.Plot.GetCoordinates(pixel).X;
        if (!double.IsFinite(x))
        {
            HideReadout();
            return;
        }
        int index = Math.Clamp((int)Math.Round(x), chart.FirstIndex, chart.LastIndex);
        if (!PositionGuide(chart, index))
        {
            HideReadout();
            return;
        }

        foreach (var other in _charts)
            if (other != chart) PositionGuide(other, index);

        if (index != _hoverIndex)
        {
            UpdateReadout(_vm.Points[index]);
            _hoverIndex = index;
        }
        HoverLayer.Visibility = Visibility.Visible;
        PositionCard(chart.Guide.X1, e.GetPosition(HoverLayer).Y);
    }

    private bool PositionGuide(TrendChart chart, int index)
    {
        var plot = chart.Host.Plot;
        var area = plot.LastRender.DataRect;
        if (index < chart.FirstIndex || index > chart.LastIndex || area.Width <= 0)
        {
            chart.Guide.Visibility = Visibility.Hidden;
            return false;
        }

        double x = plot.GetPixel(new Coordinates(index, 0)).X;
        if (!double.IsFinite(x) || x < area.Left || x > area.Right)
        {
            chart.Guide.Visibility = Visibility.Hidden;
            return false;
        }

        var origin = chart.Host.TranslatePoint(new System.Windows.Point(0, 0), HoverLayer);
        double scale = chart.Host.DisplayScale;
        chart.Guide.X1 = chart.Guide.X2 = origin.X + x / scale;
        chart.Guide.Y1 = origin.Y + area.Top / scale;
        chart.Guide.Y2 = origin.Y + area.Bottom / scale;
        chart.Guide.Visibility = Visibility.Visible;
        return true;
    }

    private void PositionCard(double guideX, double mouseY)
    {
        const double gap = 12;
        double cardWidth = HoverCard.Width;
        HoverCard.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double cardHeight = Math.Max(120, HoverCard.DesiredSize.Height);
        double width = HoverLayer.ActualWidth;
        double height = HoverLayer.ActualHeight;
        double left = guideX + gap + cardWidth <= width ? guideX + gap : guideX - gap - cardWidth;
        double top = mouseY + gap + cardHeight <= height ? mouseY + gap : mouseY - gap - cardHeight;
        Canvas.SetLeft(HoverCard, Math.Clamp(left, 0, Math.Max(0, width - cardWidth)));
        Canvas.SetTop(HoverCard, Math.Clamp(top, 0, Math.Max(0, height - cardHeight)));
    }

    private void UpdateReadout(MarketStatisticsPoint row)
    {
        static string Amount(decimal? value) => value is decimal amount
            ? (amount / YuanPerTrillion).ToString("#,##0.00##") + " 万亿元" : "—";

        HoverDate.Text = row.TradeDate;
        HoverTotalCap.Text = "总市值  " + Amount(row.TotalCap);
        HoverFloatCap.Text = "流通市值  " + Amount(row.FloatCap);
        HoverTurnover.Text = "成交额  " + Amount(row.TurnoverAmount);
        var ratio = row.TurnoverToCapPct is decimal value ? value.ToString("0.00##") + "%" : "—";
        HoverRatio.Text = "成交额 / 市值比  " + ratio;
        string source = row.TurnoverSource switch
        {
            "OFFICIAL" => "交易所",
            "TDX" => "通达信",
            "MIXED" => "交易所与通达信",
            "STOCK" => "逐股汇总",
            _ => "—"
        };
        HoverSource.Text = "成交额来源  " + source;
    }

    private void PlotMouseLeave(object sender, MouseEventArgs e) => HideReadout();

    private void HideReadout()
    {
        _hoverIndex = -1;
        HoverLayer.Visibility = Visibility.Hidden;
    }

    private sealed class TrendChart
    {
        public TrendChart(WpfPlot host, Line guide)
        {
            Host = host;
            Guide = guide;
            Host.Plot.Axes.Rules.Add(Boundary);
        }

        public WpfPlot Host { get; }
        public Line Guide { get; }
        public HorizontalDataBoundary Boundary { get; } = new();
        public int FirstIndex { get; set; }
        public int LastIndex { get; set; } = -1;
    }
}
