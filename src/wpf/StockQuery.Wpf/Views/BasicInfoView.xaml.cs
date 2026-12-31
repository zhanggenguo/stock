using System.Windows.Controls;

namespace StockQuery.Wpf.Views;

/// <summary>基础信息页签：沿用 MainForm 的工具栏 + 行业树 + 公司列表布局，逻辑在 MainWindowViewModel。</summary>
public partial class BasicInfoView : UserControl
{
    public BasicInfoView()
    {
        InitializeComponent();
    }
}
