using ScottPlot;

namespace StockQuery.Wpf.Charting;

/// <summary>图表宿主抽象。View 实现它把 WpfPlot 的 Plot 暴露给纯 C# 的 PriceChartController。</summary>
public interface IChartHost
{
    Plot Plot { get; }
    void RefreshChart();
}
