using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace StockQuery.Wpf.Behaviors;

/// <summary>
/// 通用 RoutedEvent → ICommand 桥接。用于 DataGrid 双击 / 右键按下 / Loaded 等
/// 在 MVVM 下不方便直接写 code-behind 的事件。
/// </summary>
public static class EventToCommand
{
    // ---- MouseDoubleClick ----
    public static readonly DependencyProperty MouseDoubleClickProperty =
        DependencyProperty.RegisterAttached("MouseDoubleClick", typeof(ICommand), typeof(EventToCommand),
            new PropertyMetadata(null, OnMouseDoubleClickChanged));

    public static ICommand? GetMouseDoubleClick(DependencyObject obj) => (ICommand?)obj.GetValue(MouseDoubleClickProperty);
    public static void SetMouseDoubleClick(DependencyObject obj, ICommand? value) => obj.SetValue(MouseDoubleClickProperty, value);

    private static void OnMouseDoubleClickChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Control control)
        {
            control.MouseDoubleClick -= OnMouseDoubleClick;
            if (e.NewValue != null) control.MouseDoubleClick += OnMouseDoubleClick;
        }
    }

    private static void OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DependencyObject obj)
            GetMouseDoubleClick(obj)?.Execute(GetRowItem(e.OriginalSource as DependencyObject));
    }

    // ---- PreviewMouseRightButtonDown（右键先选中行，再执行命令）----
    public static readonly DependencyProperty PreviewMouseRightButtonDownProperty =
        DependencyProperty.RegisterAttached("PreviewMouseRightButtonDown", typeof(ICommand), typeof(EventToCommand),
            new PropertyMetadata(null, OnPreviewRightDownChanged));

    public static ICommand? GetPreviewMouseRightButtonDown(DependencyObject obj) =>
        (ICommand?)obj.GetValue(PreviewMouseRightButtonDownProperty);
    public static void SetPreviewMouseRightButtonDown(DependencyObject obj, ICommand? value) =>
        obj.SetValue(PreviewMouseRightButtonDownProperty, value);

    private static void OnPreviewRightDownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Control control)
        {
            control.PreviewMouseRightButtonDown -= OnPreviewRightDown;
            if (e.NewValue != null) control.PreviewMouseRightButtonDown += OnPreviewRightDown;
        }
    }

    private static void OnPreviewRightDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DependencyObject obj) return;
        var item = GetRowItem(e.OriginalSource as DependencyObject);
        // 等价旧版 DataGridView.CellMouseDown：右键落到被点行，防止菜单作用于上一行。
        if (sender is DataGrid grid && item != null) grid.SelectedItem = item;
        GetPreviewMouseRightButtonDown(obj)?.Execute(item);
    }

    // ---- Loaded ----
    public static readonly DependencyProperty LoadedCommandProperty =
        DependencyProperty.RegisterAttached("LoadedCommand", typeof(ICommand), typeof(EventToCommand),
            new PropertyMetadata(null, OnLoadedChanged));

    public static ICommand? GetLoadedCommand(DependencyObject obj) => (ICommand?)obj.GetValue(LoadedCommandProperty);
    public static void SetLoadedCommand(DependencyObject obj, ICommand? value) => obj.SetValue(LoadedCommandProperty, value);

    private static void OnLoadedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element)
        {
            element.Loaded -= OnLoaded;
            if (e.NewValue != null) element.Loaded += OnLoaded;
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is DependencyObject obj)
            GetLoadedCommand(obj)?.Execute(null);
    }

    /// <summary>从事件源向上查找所属 DataGridRow，取其 DataContext。</summary>
    private static object? GetRowItem(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is DataGridRow row) return row.DataContext;
            source = VisualTreeHelper.GetParent(source);
        }
        return null;
    }
}
