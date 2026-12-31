using System.Windows.Input;
using ScottPlot;
using ScottPlot.Interactivity.UserActionResponses;
using ScottPlot.TickGenerators;
using ScottPlot.WPF;
using StockQuery.Wpf.ViewModels;

namespace StockQuery.Wpf.Charting;

/// <summary>应用内所有桌面图表共用的滚轮设置。</summary>
public sealed class ChartWheelSettings : ViewModelBase
{
    private bool _zoomX = true;
    private bool _zoomY;
    public bool ZoomX { get => _zoomX; set => SetField(ref _zoomX, value); }
    public bool ZoomY { get => _zoomY; set => SetField(ref _zoomY, value); }
}

/// <summary>按指针位置缩放选中的轴，保留其他轴的范围。</summary>
public static class ChartWheelZoom
{
    public static void Attach(WpfPlot host, Action<double, double>? constrainX = null,
        Action<bool>? afterZoom = null, Func<bool>? canZoom = null)
    {
        // 避免 ScottPlot 默认滚轮再次缩放未选中的轴。
        host.UserInputProcessor.RemoveAll<MouseWheelZoom>();
        var settings = (ChartWheelSettings)System.Windows.Application.Current.FindResource("ChartWheelSettings");
        host.PreviewMouseWheel += (_, e) =>
        {
            var point = e.GetPosition(host);
            var area = host.Plot.LastRender.DataRect;
            float px = (float)(point.X * host.DisplayScale);
            float py = (float)(point.Y * host.DisplayScale);
            if (canZoom?.Invoke() == false || e.Delta == 0 || area.Width <= 0 || area.Height <= 0) return;

            bool inData = area.Contains(px, py);
            // 绘图区使用全局选项，刻度区只缩放鼠标所在的轴。
            var hoveredAxis = inData ? null : host.Plot.GetAxis(new Pixel(px, py));
            bool zoomX = inData ? settings.ZoomX : hoveredAxis is IXAxis;
            bool zoomY = inData ? settings.ZoomY : hoveredAxis is IYAxis;
            if (!zoomX && !zoomY) return;

            double factor = Math.Pow(0.8, e.Delta / 120.0);
            if (!double.IsFinite(factor) || factor <= 0) return;
            var axes = host.Plot.Axes;
            double fx = (px - area.Left) / area.Width;
            double fy = (area.Bottom - py) / area.Height;
            var limits = axes.GetLimits();
            if (zoomX && TryZoom(limits.Left, limits.Right, fx, factor, 1, out var left, out var right))
            {
                if (constrainX is null) axes.SetLimitsX(left, right);
                else constrainX(left, right);
            }
            if (zoomY)
            {
                // 各纵轴使用自己的单位与范围，缩放比例保持一致。
                foreach (var axis in axes.GetYAxes().Where(a => a.IsVisible && (inData || ReferenceEquals(a, hoveredAxis))))
                {
                    var y = axes.GetLimits(axes.Bottom, axis);
                    if (TryZoom(y.Bottom, y.Top, fy, factor, 0, out var bottom, out var top))
                        axes.SetLimitsY(bottom, top, axis);
                }
            }
            afterZoom?.Invoke(zoomX);
            host.Refresh();
            e.Handled = true;
        };
    }

    /// <summary>按当前可视交易日范围生成日期刻度。</summary>
    public static void UpdateIndexTicks(Plot plot, int first, int last, Func<int, string> label)
    {
        if (last < first) return;
        var limits = plot.Axes.GetLimits();
        int start = (int)Math.Clamp(Math.Ceiling(limits.Left), first, last);
        int end = (int)Math.Clamp(Math.Floor(limits.Right), first, last);
        if (end < start) return;
        int step = Math.Max(1, (int)Math.Ceiling((end - start + 1) / 8.0));
        var ticks = new List<Tick>();
        for (int i = start; i <= end; i += step) ticks.Add(new Tick(i, label(i)));
        plot.Axes.Bottom.TickGenerator = new NumericManual(ticks.ToArray());
    }

    private static bool TryZoom(double min, double max, double fraction, double factor, double minimumWidth,
        out double nextMin, out double nextMax)
    {
        nextMin = min;
        nextMax = max;
        double width = max - min;
        if (!double.IsFinite(width) || width <= 0) return false;
        double nextWidth = Math.Max(minimumWidth, width * factor);
        if (!double.IsFinite(nextWidth) || nextWidth <= 0 || nextWidth < Math.Max(1, Math.Abs(min)) * 1e-12)
            return false;
        double anchor = min + width * Math.Clamp(fraction, 0, 1);
        nextMin = anchor - nextWidth * Math.Clamp(fraction, 0, 1);
        nextMax = nextMin + nextWidth;
        return double.IsFinite(nextMin) && double.IsFinite(nextMax) && nextMax > nextMin;
    }
}
