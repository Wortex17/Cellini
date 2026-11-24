using System.ComponentModel;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Cellini.GUILib.Widgets.DataGrids;
using Material.Icons;
using Material.Icons.Avalonia;

namespace Cellini.AvaloniaUI.Controls;

/// <summary>
/// Shows the <see cref="DataGridViewModel"/> in its <see cref="StyledElement.DataContext"/> with Avalonia's <see cref="DataGrid"/>:
/// builds the columns from the column models and keeps both in sync, both ways.
/// </summary>
/// <remarks>
/// <para>
/// Sorting is done by the view model, so other views of the same rows share its order. Header clicks are passed on to it,
/// and the grid's own sorting is never used. The header shows the sort direction with its own chevron.
/// </para>
/// <para>
/// Cells show <see cref="DataGridColumnViewModel.ValuePath"/> as text, trimmed with an ellipsis.
/// Subclasses override <see cref="CreateCellContent"/> for columns that need more, eg. an icon.
/// </para>
/// <para>
/// Read-only, whole rows selected, several with Ctrl and Shift. Styled by the <c>widget-grid</c> class, see <c>App.axaml</c>.
/// </para>
/// </remarks>
public class DataGridWidget : DataGrid
{
    public DataGridWidget()
    {
        AutoGenerateColumns = false;
        IsReadOnly = true;
        CanUserReorderColumns = false;
        CanUserResizeColumns = true;
        GridLinesVisibility = DataGridGridLinesVisibility.None;
        HeadersVisibility = DataGridHeadersVisibility.Column;
        SelectionMode = DataGridSelectionMode.Extended;
        Classes.Add("widget-grid");

        Sorting += HandleSorting;
        _widthCommitTimer = new DispatcherTimer { Interval = WidthCommitDelay };
        _widthCommitTimer.Tick += HandleWidthCommitTimerTick;
    }

    protected override Type StyleKeyOverride => typeof(DataGrid);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Bind(DataContext as DataGridViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // Keeps a resize the user just did, eg. when the window closes right after it
        CommitColumnWidths();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Creates the content of one cell of <paramref name="column"/>; its data context is the row
    /// </summary>
    protected virtual Control CreateCellContent(DataGridColumnViewModel column)
    {
        var textBlock = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = ToTextAlignment(column.Alignment),
            VerticalAlignment = VerticalAlignment.Center,
        };
        textBlock.Classes.Add("cell");
        if (column.ValuePath is { } valuePath)
            textBlock.Bind(TextBlock.TextProperty, new Binding(valuePath));
        return textBlock;
    }

    protected static TextAlignment ToTextAlignment(DataGridColumnAlignment alignment)
        => alignment == DataGridColumnAlignment.End ? TextAlignment.Right : TextAlignment.Left;

    private void Bind(DataGridViewModel? viewModel)
    {
        if (viewModel == _viewModel)
            return;

        CommitColumnWidths();
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= HandleViewModelPropertyChanged;
            _viewModel.RowsSorted -= HandleRowsSorted;
            foreach (var boundColumn in _boundColumns)
                boundColumn.Unbind();
        }
        _boundColumns.Clear();
        ItemsSource = null;
        _rowsView = null;
        Columns.Clear();

        _viewModel = viewModel;
        if (viewModel is null)
            return;

        CanUserSortColumns = viewModel.IsSortingByHeaderEnabled;
        viewModel.PropertyChanged += HandleViewModelPropertyChanged;
        viewModel.RowsSorted += HandleRowsSorted;
        foreach (var column in viewModel.Columns)
        {
            var boundColumn = new BoundColumn(this, column);
            _boundColumns.Add(boundColumn);
            Columns.Add(boundColumn.GridColumn);
        }
        _rowsView = new DataGridCollectionView(viewModel.RowsSource);
        ItemsSource = _rowsView;
    }

    private void HandleViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DataGridViewModel.IsSortingByHeaderEnabled) && _viewModel is not null)
            CanUserSortColumns = _viewModel.IsSortingByHeaderEnabled;
    }

    /// <summary>
    /// Shows the new order of the rows. The grid's view of the rows does not follow moves within the source collection,
    /// which is how the view model reorders them.
    /// </summary>
    private void HandleRowsSorted(object? sender, EventArgs e)
    {
        if (_rowsView is null)
            return;
        _rowsView.SortDescriptions.Clear();
        _rowsView.Refresh();
    }

    /// <summary>
    /// Sorts via the view model instead of letting the grid sort its own view of the rows
    /// </summary>
    private void HandleSorting(object? sender, DataGridColumnEventArgs e)
    {
        e.Handled = true;
        if (_boundColumns.FirstOrDefault(boundColumn => boundColumn.GridColumn == e.Column) is { } sortedColumn)
            _viewModel?.SortByHeader(sortedColumn.Model);
    }

    /// <summary>
    /// Called while the user drags a column edge; the width is stored once the dragging paused
    /// </summary>
    private void RestartWidthCommitTimer()
    {
        _widthCommitTimer.Stop();
        _widthCommitTimer.Start();
    }

    private void HandleWidthCommitTimerTick(object? sender, EventArgs e) => CommitColumnWidths();

    private void CommitColumnWidths()
    {
        _widthCommitTimer.Stop();
        if (_viewModel is null)
            return;
        foreach (var boundColumn in _boundColumns)
        {
            var width = boundColumn.GridColumn.Width.IsAbsolute ? boundColumn.GridColumn.Width.Value : boundColumn.GridColumn.ActualWidth;
            if (width > 0)
                _viewModel.ResizeColumn(boundColumn.Model, width);
        }
    }

    private static readonly TimeSpan WidthCommitDelay = TimeSpan.FromMilliseconds(300);

    // Lets header clicks reach the Sorting event; the grid never sorts with it, as the event is handled
    private static readonly System.Collections.IComparer IgnoredSortComparer = Comparer<object>.Create((_, _) => 0);

    private readonly DispatcherTimer _widthCommitTimer;
    private readonly List<BoundColumn> _boundColumns = [];
    private DataGridViewModel? _viewModel;
    private DataGridCollectionView? _rowsView;

    /// <summary>
    /// A column model and the grid column showing it, synced both ways
    /// </summary>
    private sealed class BoundColumn
    {
        public DataGridColumnViewModel Model { get; }

        public DataGridColumn GridColumn { get; }

        public BoundColumn(DataGridWidget owner, DataGridColumnViewModel model)
        {
            _owner = owner;
            Model = model;
            // Centered above the title like in Explorer, so it takes no width from the title.
            // The header template keeps a fixed slot for the grid's own sort arrow, which is never shown, so there is no room beside the title
            _sortIcon = new MaterialIcon
            {
                Width = 10,
                Height = 10,
                Opacity = 0.6,
                // The glyph sits in the middle of its box; this moves it to the top edge, clear of the title
                Margin = new Thickness(0, -3, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
            };
            var headerText = new TextBlock
            {
                Text = model.Header,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = ToTextAlignment(model.Alignment),
                VerticalAlignment = VerticalAlignment.Center,
            };
            GridColumn = new DataGridTemplateColumn
            {
                Header = new Panel { Children = { headerText, _sortIcon } },
                CellTemplate = new FuncDataTemplate<object?>((_, _) => owner.CreateCellContent(model), supportsRecycling: true),
                Width = new DataGridLength(model.Width),
                MinWidth = model.MinWidth,
                IsVisible = model.IsVisible,
                CanUserSort = model.CanSort,
                CustomSortComparer = model.CanSort ? IgnoredSortComparer : null,
            };
            UpdateSortIcon();

            model.PropertyChanged += HandleModelPropertyChanged;
            GridColumn.PropertyChanged += HandleGridColumnPropertyChanged;
        }

        public void Unbind()
        {
            Model.PropertyChanged -= HandleModelPropertyChanged;
            GridColumn.PropertyChanged -= HandleGridColumnPropertyChanged;
        }

        private void HandleModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            _isApplyingModel = true;
            try
            {
                switch (e.PropertyName)
                {
                    case nameof(DataGridColumnViewModel.Width):
                        if (GridColumn.Width.Value != Model.Width)
                            GridColumn.Width = new DataGridLength(Model.Width);
                        break;
                    case nameof(DataGridColumnViewModel.IsVisible):
                        GridColumn.IsVisible = Model.IsVisible;
                        break;
                    case nameof(DataGridColumnViewModel.SortDirection):
                        UpdateSortIcon();
                        break;
                }
            }
            finally
            {
                _isApplyingModel = false;
            }
        }

        private void HandleGridColumnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == DataGridColumn.WidthProperty && !_isApplyingModel)
                _owner.RestartWidthCommitTimer();
        }

        private void UpdateSortIcon()
        {
            _sortIcon.IsVisible = Model.SortDirection is not null;
            _sortIcon.Kind = Model.SortDirection == ListSortDirection.Descending ? MaterialIconKind.ChevronDown : MaterialIconKind.ChevronUp;
        }

        private readonly DataGridWidget _owner;
        private readonly MaterialIcon _sortIcon;
        private bool _isApplyingModel;
    }
}
