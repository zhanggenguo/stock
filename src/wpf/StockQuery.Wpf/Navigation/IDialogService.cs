using System.Windows;
using StockQuery.Wpf.ViewModels;

namespace StockQuery.Wpf.Navigation;

/// <summary>窗口导航与消息框抽象，供 ViewModel 打开子窗口而不直接依赖 Window 类型。</summary>
public interface IDialogService
{
    void ShowMessage(string text, string title, MessageBoxImage icon = MessageBoxImage.Information);
    bool Confirm(string text, string title);                 // OK / Cancel
    bool ConfirmYesNo(string text, string title);            // Yes / No
    void ShowDetail(Company company, System.Windows.Window owner);
    void ShowInfoSources(System.Windows.Window owner);
    void ShowCollection(System.Windows.Window owner);
    void Close(Window window);
}
