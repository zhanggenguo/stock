using System.Windows.Controls;
using StockQuery.Wpf.ViewModels;

namespace StockQuery.Wpf.Views;
public partial class MarketWorkspaceView : UserControl
{
    public MarketWorkspaceView() => InitializeComponent();

    private void AnalyzeDeviationRequested(DateOnly date)
    {
        if (DataContext is not MarketWorkspaceContext context) return;
        context.SelectedSection = MarketWorkspaceContext.DeviationSection;
        context.Deviation.OpenFrom(date);
    }
}
