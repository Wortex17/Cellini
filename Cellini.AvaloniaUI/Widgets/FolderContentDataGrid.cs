using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using Cellini.AvaloniaUI.Controls;
using Cellini.GUILib.Widgets.DataGrids;
using Cellini.GUILib.Widgets.FolderContent;

namespace Cellini.AvaloniaUI.Widgets;

/// <summary>
/// The details view of a folder, ie. a <see cref="DataGridWidget"/> of a <see cref="FolderContentGridViewModel"/>.
/// Adds the folder or file icon to the name column, tones down the other columns and fades hidden items.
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
        var folderIcon = CreateIcon("FolderIconGeometry", "FolderIconBrush");
        folderIcon.Bind(IsVisibleProperty, new Binding(nameof(FolderItemViewModel.IsContainer)));
        var fileIcon = CreateIcon("FileIconGeometry", "FileIconBrush");
        fileIcon.Bind(IsVisibleProperty, new Binding(nameof(FolderItemViewModel.IsContainer)) { Converter = BoolConverters.Not });

        var icons = new Panel { Width = 16, Height = 16, Margin = new Thickness(8, 0, 0, 0), Children = { folderIcon, fileIcon } };
        DockPanel.SetDock(icons, Dock.Left);
        var text = base.CreateCellContent(column);
        return new DockPanel { Children = { icons, text } };
    }

    private PathIcon CreateIcon(string geometryKey, string brushKey) => new()
    {
        Width = 16,
        Height = 16,
        VerticalAlignment = VerticalAlignment.Center,
        Data = this.FindResource(geometryKey) as Geometry,
        Foreground = this.FindResource(brushKey) as IBrush,
    };
}
