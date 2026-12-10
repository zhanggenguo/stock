using System.Windows;
using StockQuery.Wpf.ViewModels;

namespace StockQuery.Wpf.Views;

/// <summary>信息来源窗口。极薄 code-behind，业务在 InfoSourceViewModel。</summary>
public partial class InfoSourceWindow : Window
{
    public InfoSourceWindow()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is InfoSourceViewModel vm)
                vm.CloseRequested += (_, _) => Close();
        };
    }
}
