using System.Windows;
using System.Windows.Input;
using ScottPlot;
using StockQuery.Wpf.Charting;
using StockQuery.Wpf.ViewModels;

namespace StockQuery.Wpf.Views;

/// <summary>
/// 详情窗口。极薄 code-behind：仅负责把 WpfPlot 适配成 IChartHost、
/// 转换鼠标坐标、弹价格轴警告与关闭窗口；业务全部在 DetailViewModel。
/// </summary>
public partial class DetailWindow : Window, IChartHost
{
    private DetailViewModel? ViewModel => DataContext as DetailViewModel;

    public DetailWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.AttachChart(this);
        if (ViewModel != null)
        {
            ViewModel.ShowAxisWarningRequested += (_, _) =>
                MessageBox.Show("请确保最大值大于最小值、刻度间隔大于 0，且刻度数不超过 100。",
                    "价格轴设置", MessageBoxButton.OK, MessageBoxImage.Warning);
            ViewModel.CloseRequested += (_, _) => Close();
        }
    }

    // ---- IChartHost ----
    public Plot Plot => PricePlot.Plot;
    public void RefreshChart() => PricePlot.Refresh();

    // ---- 图表交互 ----
    private void PricePlot_MouseMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(PricePlot);
        var pixel = new Pixel((float)(p.X * PricePlot.DisplayScale),
                              (float)(p.Y * PricePlot.DisplayScale));
        ViewModel?.ChartMouseMoveCommand.Execute(pixel);
    }

    private void PricePlot_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        // 滚轮高频触发：Dispatcher.BeginInvoke 合并到后台优先级，等价旧版 BeginInvoke 去抖。
        Dispatcher.BeginInvoke(new Action(() => ViewModel?.ChartMouseWheelCommand.Execute(null)));
    }

    private void PricePlot_MouseUp(object sender, MouseButtonEventArgs e) =>
        ViewModel?.ChartMouseUpCommand.Execute(null);
}
