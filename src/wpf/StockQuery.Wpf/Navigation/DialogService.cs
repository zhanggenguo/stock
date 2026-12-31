using System.Windows;
using StockQuery.Wpf.ViewModels;
using StockQuery.Wpf.Views;

namespace StockQuery.Wpf.Navigation;

/// <summary>
/// 窗口导航实现：用工厂创建窗口、注入 ViewModel、设置 Owner 后 ShowDialog。
/// 3 个固定弹出窗口无需通用 ViewLocator；股东透视已改为主窗口页签。
/// </summary>
public sealed class DialogService : IDialogService
{
    private readonly Func<Company, Window, DetailWindow> _detailFactory;
    private readonly Func<Window, InfoSourceWindow> _infoSourceFactory;
    private readonly Func<Window, CollectionWindow> _collectionFactory;

    public DialogService(
        Func<Company, Window, DetailWindow> detailFactory,
        Func<Window, InfoSourceWindow> infoSourceFactory,
        Func<Window, CollectionWindow> collectionFactory)
    {
        _detailFactory = detailFactory;
        _infoSourceFactory = infoSourceFactory;
        _collectionFactory = collectionFactory;
    }

    public void ShowMessage(string text, string title, MessageBoxImage icon = MessageBoxImage.Information) =>
        MessageBox.Show(text, title, MessageBoxButton.OK, icon);

    public bool Confirm(string text, string title) =>
        MessageBox.Show(text, title, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;

    public bool ConfirmYesNo(string text, string title) =>
        MessageBox.Show(text, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void ShowDetail(Company company, Window owner)
    {
        var window = _detailFactory(company, owner);
        window.Owner = owner;
        window.ShowDialog();
    }

    public void ShowInfoSources(Window owner)
    {
        var window = _infoSourceFactory(owner);
        window.Owner = owner;
        window.ShowDialog();
    }

    public void ShowCollection(Window owner)
    {
        var window = _collectionFactory(owner);
        window.Owner = owner;
        window.ShowDialog();
    }

    public void Close(Window window) => window.Close();
}
