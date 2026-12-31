using ScottPlot;

namespace StockQuery.Wpf.Charting;

/// <summary>Keep the horizontal viewport within the first and last data slots.</summary>
public sealed class HorizontalDataBoundary : IAxisRule
{
    private double? _left, _right;

    public void SetCount(int count)
    {
        SetRange(0, count - 1);
    }

    public void SetRange(int first, int last)
    {
        _left = last >= first ? first - 0.5 : null;
        _right = last >= first ? last + 0.5 : null;
    }

    public void Apply(RenderPack renderPack, bool beforeLayout)
    {
        if (_left is not double min || _right is not double max) return;
        var axes = renderPack.Plot.Axes;
        var limits = axes.GetLimits();
        if (!double.IsFinite(limits.Left) || !double.IsFinite(limits.Right)) return;
        double width = limits.Right - limits.Left;
        if (width <= 0) return;
        width = Math.Min(width, max - min);
        double left = Math.Clamp(limits.Left, min, max - width);
        double right = left + width;
        if (Math.Abs(left - limits.Left) > 1e-9 || Math.Abs(right - limits.Right) > 1e-9)
            axes.SetLimitsX(left, right);
    }
}
