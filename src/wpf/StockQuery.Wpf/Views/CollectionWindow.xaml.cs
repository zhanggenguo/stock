using System.Windows;

namespace StockQuery.Wpf.Views;

/// <summary>采集管理窗口。极薄 code-behind，业务与轮询状态机在 CollectionViewModel。</summary>
public partial class CollectionWindow : Window
{
    public CollectionWindow()
    {
        InitializeComponent();
    }
}
