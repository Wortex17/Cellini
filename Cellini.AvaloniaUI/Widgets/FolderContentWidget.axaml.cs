using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Cellini.GUILib.Widgets.FolderContent;

namespace Cellini.AvaloniaUI.Widgets;

public partial class FolderContentWidget : UserControl
{
    public FolderContentWidget()
    {
        InitializeComponent();
        // Tunnels, as the grid uses Enter itself to move to the next row
        DetailsGrid.AddHandler(KeyDownEvent, HandleItemsKeyDown, RoutingStrategies.Tunnel);
        IconsList.AddHandler(KeyDownEvent, HandleItemsKeyDown, RoutingStrategies.Tunnel);
    }

    private FolderContentViewModel? ViewModel => DataContext as FolderContentViewModel;

    private void HandleItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Use the item under the pointer, not the selection, which may span several items
        var itemContainer = (Control?)(e.Source as Control)?.FindAncestorOfType<DataGridRow>(includeSelf: true)
            ?? (e.Source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        if (itemContainer?.DataContext is FolderItemViewModel item)
            ViewModel?.OpenItemCommand.Execute(item);
    }

    /// <summary>
    /// Enter opens the current item, like a double click
    /// </summary>
    private void HandleItemsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None)
            return;
        var item = sender switch
        {
            DataGrid grid => grid.SelectedItem,
            ListBox listBox => listBox.SelectedItem,
            _ => null,
        };
        if (item is FolderItemViewModel folderItem)
        {
            ViewModel?.OpenItemCommand.Execute(folderItem);
            e.Handled = true;
        }
    }

    private void HandleSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // Only the shown view reports, as the hidden one keeps its own, stale selection
        if (ViewModel is not { } viewModel || sender is not Control { IsEffectivelyVisible: true })
            return;
        viewModel.SelectedCount = sender switch
        {
            DataGrid grid => grid.SelectedItems.Count,
            ListBox listBox => listBox.SelectedItems?.Count ?? 0,
            _ => viewModel.SelectedCount,
        };
    }
}
