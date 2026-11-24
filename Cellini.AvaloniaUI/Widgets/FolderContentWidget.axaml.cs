using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Cellini.GUILib.Widgets.FolderContent;
using Cellini.GUILib.Widgets.NodeActions;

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

    private static Control? FindItemContainer(object? source)
        => (Control?)(source as Control)?.FindAncestorOfType<DataGridRow>(includeSelf: true)
            ?? (source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);

    private void HandleItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Use the item under the pointer, not the selection, which may span several items
        if (FindItemContainer(e.Source)?.DataContext is FolderItemViewModel item)
            ViewModel?.OpenItemCommand.Execute(item);
    }

    /// <summary>
    /// Enter runs the default actions of the selection, eg. enters a folder or opens files
    /// </summary>
    private void HandleItemsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || ViewModel is not { SelectedCount: > 0 } viewModel)
            return;
        viewModel.SelectionActions.RunDefaultActionsCommand.Execute(null);
        e.Handled = true;
    }

    private void HandleSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // Only the shown view reports, as the hidden one keeps its own, stale selection
        if (ViewModel is not { } viewModel || sender is not Control { IsEffectivelyVisible: true })
            return;
        var selectedItems = sender switch
        {
            DataGrid grid => grid.SelectedItems,
            ListBox listBox => listBox.SelectedItems,
            _ => null,
        };
        viewModel.SetSelection(selectedItems?.OfType<FolderItemViewModel>().ToList() ?? []);
    }

    /// <summary>
    /// Shows the selection's actions for a right click on an item, the location's actions for a right click on empty space, like Explorer
    /// </summary>
    private void HandleContentContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
            return;
        NodeActionsViewModel actions;
        if (FindItemContainer(e.Source)?.DataContext is FolderItemViewModel item)
        {
            // An item outside the selection becomes the selection, so the menu is about the item under the pointer
            if (!viewModel.SelectedItems.Contains(item))
                SelectOnly(item);
            actions = viewModel.SelectionActions;
        }
        else
        {
            actions = viewModel.LocationActions;
        }

        var flyout = new MenuFlyout
        {
            ItemsSource = actions.MenuItems,
            ItemContainerTheme = (ControlTheme?)this.FindResource("NodeActionMenuItemTheme"),
        };
        // A context menu key has no pointer position; the menu then opens below the content
        flyout.ShowAt(this, showAtPointer: e.TryGetPosition(this, out _));
        e.Handled = true;
    }

    private void SelectOnly(FolderItemViewModel item)
    {
        if (DetailsGrid.IsEffectivelyVisible)
        {
            DetailsGrid.SelectedItems.Clear();
            DetailsGrid.SelectedItem = item;
        }
        else
        {
            IconsList.SelectedItems?.Clear();
            IconsList.SelectedItem = item;
        }
    }
}
