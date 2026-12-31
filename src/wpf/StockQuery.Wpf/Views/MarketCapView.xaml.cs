using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ScottPlot;
using ScottPlot.Plottables;
using ScottPlot.TickGenerators;
using StockQuery.Wpf.Charting;
using StockQuery.Wpf.ViewModels;

namespace StockQuery.Wpf.Views;

/// <summary>
/// 总市值趋势页签：极薄 code-behind，负责把 ScottPlot 图表画出来并把鼠标位置换算成交易日下标。
/// VM 在趋势数据更新时触发 TrendChanged，在选中交易日变化时触发 SelectionChanged；
/// 数据获取、命中判定与详情文本全部在 VM，本类不持有业务状态。
/// </summary>
public partial class MarketCapView : UserControl, IChartHost
{
    private static readonly Color BarNormal = Color.FromHex("#B0C4D5");
    private static readonly Color BarSelected = Color.FromHex("#E8823C");
    private static readonly Color BarHovered = Color.FromHex("#168B9A");

    private MarketCapViewModel? _vm;
    private readonly List<Bar> _bars = [];
    private readonly HorizontalDataBoundary _boundary = new();
    private Point? _downPoint;
    private int? _hoveredIndex;
    private double _dragLeft;
    private double _dragRight;
    private bool _dragging;
    private double _lastChartX = double.NaN;
    private bool _hasRendered;
    private IReadOnlyList<MarketCapPoint>? _lastPoints;

    public MarketCapView()
    {
        InitializeComponent();
        TrendPlot.UserInputProcessor.Disable();
        ChartWheelZoom.Attach(TrendPlot, SetConstrainedX, zoomX =>
        {
            SetHoveredIndex(null);
            HideHoverCard();
            if (zoomX && _vm is { } vm)
                ChartWheelZoom.UpdateIndexTicks(Plot, 0, vm.ChartPoints.Count - 1,
                    i => vm.ChartPoints[i].TradeDate.ToString("MM-dd"));
        }, () => _hasRendered && _bars.Count > 0);
        Plot.Axes.Rules.Add(_boundary);
        Loaded += (_, _) => Attach();
        DataContextChanged += (_, _) => Attach();
    }

    public Plot Plot => TrendPlot.Plot;
    public void RefreshChart() => TrendPlot.Refresh();

    private void Attach()
    {
        if (DataContext is not MarketCapViewModel vm || ReferenceEquals(vm, _vm)) return;
        if (_vm is not null)
        {
            _vm.TrendChanged -= Render;
            _vm.SelectionChanged -= OnSelectionChanged;
        }
        _vm = vm;
        _vm.TrendChanged += Render;
        _vm.SelectionChanged += OnSelectionChanged;
        Render();
    }

    /// <summary>点柱子或点明细表都走这里：重绘以更新高亮柱与选中标记，再滚动明细表。</summary>
    private void OnSelectionChanged()
    {
        Render();
        if (_vm?.SelectedPoint is { } point) DetailGrid.ScrollIntoView(point);
    }

    private void Render()
    {
        var pts = _vm?.ChartPoints;
        // 仅对同一批数据的选中状态重绘保留缩放，切换区间即使点数相同也显示完整新范围。
        double? keepLeft = null, keepRight = null;
        (double Bottom, double Top)? keepY = null, keepRightY = null;
        if (_hasRendered && pts is not null && ReferenceEquals(pts, _lastPoints))
        {
            var limits = Plot.Axes.GetLimits();
            keepLeft = limits.Left;
            keepRight = limits.Right;
            keepY = (limits.Bottom, limits.Top);
            var rightLimits = Plot.Axes.GetLimits(Plot.Axes.Bottom, Plot.Axes.Right);
            keepRightY = (rightLimits.Bottom, rightLimits.Top);
        }
        _hasRendered = false;
        _lastPoints = pts;
        _boundary.SetCount(pts?.Count ?? 0);
        _bars.Clear();
        _hoveredIndex = null;
        HideHoverCard();
        Plot.Clear();
        Plot.Title("沪深交易所官方 A 股总市值 / 流通市值趋势");
        Plot.YLabel("总市值(万亿元)");
        Plot.Axes.Right.Label.Text = "流通市值(万亿元)";
        Plot.Axes.Right.IsVisible = true;
        Plot.Font.Automatic();
        if (pts is null || pts.Count == 0)
        {
            TrendPlot.Refresh();
            return;
        }

        var xs = new double[pts.Count];
        var volumes = new double[pts.Count];
        var ma = new List<double>();
        var maXs = new List<double>();
        var bars = new List<Bar>();
        double maxAmount = 0, maxVolume = 0;
        for (var i = 0; i < pts.Count; i++)
        {
            var p = pts[i];
            xs[i] = i;
            var amount = (double)p.TotalWanYi;
            var volume = p.FloatWanYi.HasValue ? (double)p.FloatWanYi.Value : double.NaN;
            maxAmount = Math.Max(maxAmount, amount);
            if (!double.IsNaN(volume)) maxVolume = Math.Max(maxVolume, volume);
            volumes[i] = volume;
            bars.Add(new Bar { Position = i, Value = amount, FillColor = BarNormal });
            if (p.TotalMa5.HasValue)
            {
                maXs.Add(i);
                ma.Add((double)p.TotalMa5.Value);
            }
        }
        _bars.AddRange(bars);

        var barPlot = Plot.Add.Bars(bars);
        barPlot.Axes.YAxis = Plot.Axes.Left;
        if (ma.Count > 1)
        {
            var maLine = Plot.Add.Scatter(maXs.ToArray(), ma.ToArray());
            maLine.Color = Colors.Orange;
            maLine.LineWidth = 2;
            maLine.MarkerSize = 0;
            maLine.Label = "总市值 MA5";
        }
        var volumeLine = Plot.Add.Scatter(xs, volumes);
        volumeLine.Color = Colors.Teal;
        volumeLine.LineWidth = 1.8f;
        volumeLine.MarkerSize = 0;
        volumeLine.Axes.YAxis = Plot.Axes.Right;
        volumeLine.Label = "流通市值(万亿元)";

        // 「全部」区间有 219 根柱，每根只有几像素宽，仅改柱色看不出来；
        // 在选中柱顶端加一个 12px 橙色标记点，任意密度下都能定位到选中的交易日。
        var selected = _vm?.SelectedPoint;
        if (selected is not null)
        {
            for (var i = 0; i < pts.Count; i++)
            {
                if (pts[i].TradeDate != selected.TradeDate) continue;
                var y = Math.Min((double)pts[i].TotalWanYi + maxAmount * 0.04, maxAmount * 1.10);
                var mark = Plot.Add.Scatter(new double[] { i }, new double[] { y });
                mark.Color = BarSelected;
                mark.LineWidth = 0;
                mark.MarkerSize = 12;
                break;
            }
        }

        Plot.Axes.SetLimitsY(0, maxAmount > 0 ? maxAmount * 1.15 : 1);
        Plot.Axes.SetLimitsY(0, maxVolume > 0 ? maxVolume * 1.15 : 1, Plot.Axes.Right);
        if (keepY is { } savedY) Plot.Axes.SetLimitsY(savedY.Bottom, savedY.Top);
        if (keepRightY is { } rightY) Plot.Axes.SetLimitsY(rightY.Bottom, rightY.Top, Plot.Axes.Right);
        var step = Math.Max(1, (int)Math.Ceiling(pts.Count / 10.0));
        var ticks = new List<Tick>();
        for (var i = 0; i < pts.Count; i += step)
            ticks.Add(new Tick(i, pts[i].TradeDate.ToString("MM-dd")));
        Plot.Axes.Bottom.TickGenerator = new NumericManual(ticks.ToArray());
        Plot.ShowLegend(Alignment.UpperLeft);
        if (keepLeft.HasValue)
            SetConstrainedX(keepLeft.Value, keepRight!.Value);
        else
            SetConstrainedX(-0.4, pts.Count - 0.6);
        _hasRendered = true;
        ApplyHighlight();
    }

    /// <summary>选中的柱子改橙色，其余恢复灰蓝；Bar 是可变对象，BarPlot 持有同一引用。</summary>
    private void ApplyHighlight()
    {
        if (_bars.Count == 0)
        {
            TrendPlot.Refresh();
            return;
        }
        var selected = _vm?.SelectedPoint;
        var pts = _vm?.ChartPoints;
        for (var i = 0; i < _bars.Count; i++)
        {
            var isSelected = selected is not null && pts is not null
                && i < pts.Count && pts[i].TradeDate == selected.TradeDate;
            _bars[i].FillColor = i == _hoveredIndex ? BarHovered : isSelected ? BarSelected : BarNormal;
        }
        TrendPlot.Refresh();
    }

    /// <summary>WPF 像素 → 图表坐标 X（时间正序下标，1 个下标 = 1 个交易日）。</summary>
    private double ToChartX(Point p) =>
        Plot.GetCoordinates(new Pixel((float)(p.X * TrendPlot.DisplayScale),
                                      (float)(p.Y * TrendPlot.DisplayScale))).X;

    private void TrendPlot_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || !_hasRendered) return;
        var point = e.GetPosition(TrendPlot);
        if (!IsInPlot(point)) return;
        _downPoint = point;
        var limits = Plot.Axes.GetLimits();
        _dragLeft = limits.Left;
        _dragRight = limits.Right;
        _dragging = false;
        TrendPlot.CaptureMouse();
        e.Handled = true;
    }

    private void TrendPlot_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_downPoint is not { } down) return;
        var up = e.GetPosition(TrendPlot);
        bool wasDragging = _dragging;
        _downPoint = null;
        TrendPlot.ReleaseMouseCapture();
        e.Handled = true;
        // 左键拖动是图表缩放/平移，位移超过 5px 时不视为点击，避免缩放完误选一根柱子。
        if (_vm is null || wasDragging || Math.Abs(up.X - down.X) > 5 || Math.Abs(up.Y - down.Y) > 5 || !IsInPlot(up)) return;
        // 用最后一次 MouseMove 换算出的下标，保证「悬停看到的那一根」就是「点中的那一根」；
        // 图表异步重绘期间 GetCoordinates 的 layout 可能变化，重新换算会偶发选中相邻交易日。
        var x = double.IsNaN(_lastChartX) ? ToChartX(up) : _lastChartX;
        _vm.ChartClickCommand.Execute(x);
    }

    private void TrendPlot_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_vm is null || !_hasRendered) return;
        var point = e.GetPosition(TrendPlot);
        if (_downPoint is { } down && e.LeftButton == MouseButtonState.Pressed)
        {
            if (Math.Abs(point.X - down.X) > 5 || Math.Abs(point.Y - down.Y) > 5) _dragging = true;
            if (_dragging)
            {
                var width = Plot.LastRender.DataRect.Width / TrendPlot.DisplayScale;
                if (width > 0)
                {
                    var offset = (point.X - down.X) * (_dragRight - _dragLeft) / width;
                    SetConstrainedX(_dragLeft - offset, _dragRight - offset);
                    SetHoveredIndex(null);
                    HideHoverCard();
                    TrendPlot.Refresh();
                }
                return;
            }
        }
        if (!IsInPlot(point))
        {
            SetHoveredIndex(null);
            HideHoverCard();
            _lastChartX = double.NaN;
            _vm.ResetHover();
            return;
        }
        var pixel = new Pixel((float)(point.X * TrendPlot.DisplayScale),
                              (float)(point.Y * TrendPlot.DisplayScale));
        var coordinates = Plot.GetCoordinates(pixel);
        var x = coordinates.X;
        _lastChartX = x;
        _vm.ChartHoverCommand.Execute(x);
        int index = (int)Math.Round(x);
        var hovered = index >= 0 && index < _bars.Count && Math.Abs(x - index) <= 0.4
            && coordinates.Y >= 0 && coordinates.Y <= _bars[index].Value ? index : (int?)null;
        SetHoveredIndex(hovered);
        ShowHoverCard(point, hovered);
    }

    private void ShowHoverCard(Point mouse, int? index)
    {
        if (index is not int i || _vm is null || i >= _vm.ChartPoints.Count)
        {
            HideHoverCard();
            return;
        }
        var row = _vm.ChartPoints[i];
        HoverDate.Text = row.DateText;
        HoverAmount.Text = "总市值  " + row.TotalWanYiText;
        HoverVolume.Text = "流通市值  " + row.FloatWanYiText;
        HoverPrice.Text = "上市 " + row.ListedText + "  ·  PE " + row.AvgPeText;
        HoverCard.Visibility = Visibility.Visible;
        HoverCard.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = HoverCard.DesiredSize;
        const double gap = 14;
        // 靠近右边或下边时翻到鼠标另一侧；窗口较小时仍将卡片限制在图表内。
        var left = mouse.X + gap + size.Width <= HoverLayer.ActualWidth
            ? mouse.X + gap : mouse.X - gap - size.Width;
        var top = mouse.Y + gap + size.Height <= HoverLayer.ActualHeight
            ? mouse.Y + gap : mouse.Y - gap - size.Height;
        Canvas.SetLeft(HoverCard, Math.Clamp(left, 0, Math.Max(0, HoverLayer.ActualWidth - size.Width)));
        Canvas.SetTop(HoverCard, Math.Clamp(top, 0, Math.Max(0, HoverLayer.ActualHeight - size.Height)));
    }

    private void HideHoverCard() => HoverCard.Visibility = Visibility.Collapsed;

    private bool IsInPlot(Point point) =>
        Plot.LastRender.DataRect.Contains((float)(point.X * TrendPlot.DisplayScale),
                                          (float)(point.Y * TrendPlot.DisplayScale));

    private void SetHoveredIndex(int? index)
    {
        if (_hoveredIndex == index) return;
        _hoveredIndex = index;
        ApplyHighlight();
    }

    /// <summary>将横轴窗口限制在首尾柱形边缘，并保持窗口宽度。</summary>
    private void SetConstrainedX(double left, double right)
    {
        if (_bars.Count == 0) return;
        const double firstEdge = -0.4;
        double lastEdge = _bars.Count - 0.6;
        double totalWidth = lastEdge - firstEdge;
        double width = Math.Min(right - left, totalWidth);
        if (width <= 0) return;
        if (width >= totalWidth - 1e-9)
        {
            Plot.Axes.SetLimitsX(firstEdge, lastEdge);
            return;
        }
        double adjustedLeft = Math.Clamp(left, firstEdge, Math.Max(firstEdge, lastEdge - width));
        Plot.Axes.SetLimitsX(adjustedLeft, adjustedLeft + width);
    }

    private void TrendPlot_MouseLeave(object sender, MouseEventArgs e)
    {
        _lastChartX = double.NaN;
        SetHoveredIndex(null);
        HideHoverCard();
        _vm?.ResetHover();
    }

    private void TrendPlot_LostMouseCapture(object sender, MouseEventArgs e)
    {
        _downPoint = null;
        _dragging = false;
    }
}
