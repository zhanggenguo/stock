using System.Windows;
using System.Windows.Controls;

namespace StockQuery.Wpf.Behaviors;

/// <summary>
/// WPF TreeView.SelectedItem 是只读依赖属性，无法直接 Binding。
/// 此附加属性把 SelectedItemChanged 事件桥接到可绑定的 SelectedItem 属性，
/// 并在外部设置属性时通过容器 TreeViewItem.IsSelected 完成程序化选中。
/// </summary>
public static class TreeViewSelectedItemBehavior
{
    public static readonly DependencyProperty SelectedItemProperty =
        DependencyProperty.RegisterAttached("SelectedItem", typeof(object), typeof(TreeViewSelectedItemBehavior),
            new PropertyMetadata(null, OnSelectedItemChanged));

    public static object? GetSelectedItem(DependencyObject obj) => obj.GetValue(SelectedItemProperty);
    public static void SetSelectedItem(DependencyObject obj, object? value) => obj.SetValue(SelectedItemProperty, value);

    private static void OnSelectedItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TreeView tree) return;

        // 程序化设置（如重置到根节点）：找到容器并选中。
        if (e.NewValue != null && !Equals(tree.SelectedItem, e.NewValue))
            SelectItem(tree, e.NewValue);

        tree.SelectedItemChanged -= OnTreeSelectedItemChanged;
        tree.SelectedItemChanged += OnTreeSelectedItemChanged;
    }

    private static void OnTreeSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (sender is TreeView tree)
            SetSelectedItem(tree, tree.SelectedItem);
    }

    private static void SelectItem(ItemsControl parent, object item)
    {
        var container = parent.ItemContainerGenerator.ContainerFromItem(item) as TreeViewItem;
        if (container == null)
        {
            // 层级模板：逐层展开查找。
            foreach (var child in parent.Items)
            {
                if (child is not TreeViewItem tvi)
                {
                    tvi = parent.ItemContainerGenerator.ContainerFromItem(child) as TreeViewItem;
                }
                if (tvi == null) continue;
                tvi.IsExpanded = true;
                tvi.UpdateLayout();
                if (Equals(tvi.DataContext, item) || ContainsItem(tvi, item))
                {
                    tvi.IsSelected = true;
                    tvi.BringIntoView();
                    return;
                }
            }
            return;
        }
        container.IsSelected = true;
        container.BringIntoView();
    }

    private static bool ContainsItem(TreeViewItem parent, object item)
    {
        foreach (var child in parent.Items)
        {
            var tvi = parent.ItemContainerGenerator.ContainerFromItem(child) as TreeViewItem;
            if (tvi == null) continue;
            if (Equals(tvi.DataContext, item)) { tvi.IsSelected = true; return true; }
            if (ContainsItem(tvi, item)) return true;
        }
        return false;
    }
}
