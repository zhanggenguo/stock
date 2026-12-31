using System.Windows.Controls;

namespace StockQuery.Wpf.Views;

/// <summary>股价统计页签。极薄 code-behind，统计逻辑在 PriceStatsViewModel。</summary>
public partial class PriceStatsView : UserControl
{
    public PriceStatsView()
    {
        InitializeComponent();
    }
}
