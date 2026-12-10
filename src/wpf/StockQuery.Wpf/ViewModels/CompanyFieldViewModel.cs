namespace StockQuery.Wpf.ViewModels;

/// <summary>公司资料页的单个只读字段（旧 DetailForm.Add 动态生成 Label+TextBox 的 MVVM 等价物）。</summary>
public sealed class CompanyFieldViewModel
{
    public string Label { get; }
    public string Value { get; }
    public bool IsMultiline { get; }
    public double Height => IsMultiline ? 76 : 24;

    public CompanyFieldViewModel(string label, string? value, bool multiline = false)
    {
        Label = label;
        Value = value ?? "";
        IsMultiline = multiline;
    }
}
