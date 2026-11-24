using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Cellini.GUILib.Widgets.FolderContent;

namespace Cellini.AvaloniaUI.Widgets;

public partial class FolderContentWidget : UserControl
{
    public FolderContentWidget()
    {
        InitializeComponent();
    }

    private FolderContentViewModel? ViewModel => DataContext as FolderContentViewModel;

    private void HandleItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Use the item under the pointer, not the selection, which may span several items
        var item = (e.Source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as FolderItemViewModel;
        if (item is not null)
            ViewModel?.OpenItemCommand.Execute(item);
    }

    private void HandleSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ViewModel is { } viewModel && sender is ListBox { IsVisible: true } listBox)
            viewModel.SelectedCount = listBox.SelectedItems?.Count ?? 0;
    }
}
