using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Cellini.AvaloniaUI.Controls;
using Cellini.GUILib.Widgets.DataGrids;
using Cellini.GUILib.Widgets.FolderContent;

namespace Cellini.AvaloniaUI.Widgets;

/// <summary>
/// The details view of a folder, ie. a <see cref="DataGridWidget"/> of a <see cref="FolderContentGridViewModel"/>.
/// Adds the node icon (folder or file, with hidden and link badges) to the name column, tones down the other columns and fades hidden items.
/// </summary>
public sealed class FolderContentDataGrid : DataGridWidget
{
    protected override Control CreateCellContent(DataGridColumnViewModel column)
    {
        Control content;
        if (column.Id == FolderContentGridViewModel.NameColumnId)
        {
            content = CreateNameCellContent(column);
        }
        else
        {
            // Details beside the name are less prominent, like in Explorer
            content = base.CreateCellContent(column);
            content.Classes.Add("secondary");
        }

        // A wrapper fades hidden items, so the content keeps its own opacity
        var wrapper = new Panel { Children = { content } };
        wrapper.Bind(OpacityProperty, new Binding(nameof(FolderItemViewModel.Opacity)));
        return wrapper;
    }

    private Control CreateNameCellContent(DataGridColumnViewModel column)
    {
        var icon = new NodeIcon { Width = 16, Height = 16, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.Bind(NodeIcon.IsContainerProperty, new Binding(nameof(FolderItemViewModel.IsContainer)));
        icon.Bind(NodeIcon.IsHiddenProperty, new Binding(nameof(FolderItemViewModel.IsHidden)));
        icon.Bind(NodeIcon.IsLinkProperty, new Binding(nameof(FolderItemViewModel.IsLink)));
        DockPanel.SetDock(icon, Dock.Left);
        var text = base.CreateCellContent(column);
        return new DockPanel { Children = { icon, text } };
    }
}
