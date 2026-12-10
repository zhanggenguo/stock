using System.Collections.ObjectModel;

namespace StockQuery.Wpf.ViewModels;

/// <summary>行业树节点。IndustryId 为 null 表示“全部公司”根节点，业务键不再存 Tag。</summary>
public sealed class IndustryNodeViewModel
{
    public string? IndustryId { get; }
    public string DisplayText { get; }
    public ObservableCollection<IndustryNodeViewModel> Children { get; } = new();

    public IndustryNodeViewModel(string? industryId, string displayText)
    {
        IndustryId = industryId;
        DisplayText = displayText;
    }
}
