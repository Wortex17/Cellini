using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Cellini.GUILib.Collections;
using Cellini.GUILib.Preferences;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.GUILib.Widgets.DataGrids;

/// <summary>
/// Rows shown in columns that the user can resize, show or hide, and sort by clicking their headers.
/// Keeps the user's column widths, visibility and sort order in <see cref="IUserPreferences"/>.
/// </summary>
/// <remarks>
/// Base of concrete grids, which define the columns and the type of rows, see <see cref="DataGridViewModel{TRow}"/>.
/// Only user changes are stored; defaults are not, so changed defaults reach users who did not override them.
/// Clearing the preferences resets the layout at once. Use from the UI thread.
/// </remarks>
public abstract class DataGridViewModel : ObservableObject, IDisposable
{
    public IReadOnlyList<DataGridColumnViewModel> Columns { get; }

    /// <summary>
    /// The rows in display order, for clients that bind to them untyped
    /// </summary>
    public abstract IEnumerable RowsSource { get; }

    /// <summary>
    /// Whether clicking a column header sorts by that column, like in Explorer. On by default.
    /// </summary>
    public bool IsSortingByHeaderEnabled
    {
        get => _isSortingByHeaderEnabled;
        set => SetProperty(ref _isSortingByHeaderEnabled, value);
    }

    /// <summary>
    /// The column the rows are sorted by; <c>null</c> if they keep the order they were given in
    /// </summary>
    public DataGridColumnViewModel? SortColumn
    {
        get => _sortColumn;
        private set => SetProperty(ref _sortColumn, value);
    }

    public ListSortDirection SortDirection
    {
        get => _sortDirection;
        private set => SetProperty(ref _sortDirection, value);
    }

    /// <summary>
    /// Raised after the rows were brought into a new sort order.
    /// Useful for views that do not follow moves within the rows collection, so they can refresh.
    /// </summary>
    public event EventHandler? RowsSorted;

    /// <summary>
    /// Sorts by <paramref name="column"/> after a click on its header: ascending first, then toggling the direction.
    /// Does nothing if <see cref="IsSortingByHeaderEnabled"/> is off or the column cannot be sorted by.
    /// </summary>
    public void SortByHeader(DataGridColumnViewModel column)
    {
        if (!IsSortingByHeaderEnabled || !column.CanSort)
            return;
        var direction = column == SortColumn && SortDirection == ListSortDirection.Ascending
            ? ListSortDirection.Descending
            : ListSortDirection.Ascending;
        SortBy(column, direction);
    }

    /// <summary>
    /// Sorts by <paramref name="column"/>, stored as the user's choice
    /// </summary>
    public void SortBy(DataGridColumnViewModel column, ListSortDirection direction)
    {
        if (!column.CanSort)
            throw new ArgumentException($"Column '{column.Id}' cannot be sorted by, as it has no comparison.", nameof(column));
        if (IsDefaultSort(column, direction))
            WritePreferences(() => _preferences.RemoveValue(SortKey));
        else
            WritePreferences(() => _preferences.SetValue(SortKey, new DataGridSortPreference(column.Id, direction)));
        ApplySortState(column, direction);
    }

    /// <summary>
    /// Sets the width of <paramref name="column"/>, eg. after the user dragged its edge. Not narrower than its <see cref="DataGridColumnViewModel.MinWidth"/>.
    /// </summary>
    public void ResizeColumn(DataGridColumnViewModel column, double width)
    {
        width = Math.Round(Math.Max(width, column.MinWidth));
        if (width == column.Width)
            return;
        column.Width = width;
        if (width == column.DefaultWidth)
            WritePreferences(() => _preferences.RemoveValue(WidthKey(column)));
        else
            WritePreferences(() => _preferences.SetValue(WidthKey(column), width));
    }

    /// <summary>
    /// Shows or hides <paramref name="column"/>. Stored even if it matches the default, as the user chose it explicitly.
    /// </summary>
    public void SetColumnVisible(DataGridColumnViewModel column, bool isVisible)
    {
        column.IsVisible = isVisible;
        WritePreferences(() => _preferences.SetValue(VisibilityKey(column), isVisible));
    }

    public virtual void Dispose()
    {
        _preferences.Changed -= HandlePreferencesChanged;
    }

    /// <param name="preferences">Where the layout is kept, usually a <see cref="UserPreferencesScope"/> of this grid only</param>
    /// <param name="defaultSortColumn">Column to sort by unless the user chose another; <c>null</c> to keep the given order</param>
    protected DataGridViewModel(IReadOnlyList<DataGridColumnViewModel> columns, IUserPreferences preferences, DataGridColumnViewModel? defaultSortColumn, ListSortDirection defaultSortDirection)
    {
        if (columns.Select(column => column.Id).Distinct().Count() != columns.Count)
            throw new ArgumentException("Column ids must be unique within a grid.", nameof(columns));
        if (defaultSortColumn is not null && (!columns.Contains(defaultSortColumn) || !defaultSortColumn.CanSort))
            throw new ArgumentException($"The default sort column '{defaultSortColumn.Id}' must be a sortable column of the grid.", nameof(defaultSortColumn));

        Columns = columns;
        _preferences = preferences;
        _defaultSortColumn = defaultSortColumn;
        _defaultSortDirection = defaultSortDirection;
        LoadLayout();
        preferences.Changed += HandlePreferencesChanged;
    }

    /// <summary>
    /// Brings the rows into the order of <see cref="SortColumn"/> and <see cref="SortDirection"/>
    /// </summary>
    protected abstract void SortRows();

    private const string SortKey = "sort";

    private static string WidthKey(DataGridColumnViewModel column) => $"columns.{column.Id}.width";

    private static string VisibilityKey(DataGridColumnViewModel column) => $"columns.{column.Id}.isVisible";

    private bool IsDefaultSort(DataGridColumnViewModel column, ListSortDirection direction) => column == _defaultSortColumn && direction == _defaultSortDirection;

    /// <summary>
    /// Applies the stored layout, falling back to the defaults for anything not stored or not valid anymore
    /// </summary>
    private void LoadLayout()
    {
        foreach (var column in Columns)
        {
            column.Width = _preferences.TryGetValue<double>(WidthKey(column), out var width) ? Math.Max(width, column.MinWidth) : column.DefaultWidth;
            column.IsVisible = _preferences.TryGetValue<bool>(VisibilityKey(column), out var isVisible) ? isVisible : column.IsVisibleByDefault;
        }

        var sortColumn = _defaultSortColumn;
        var sortDirection = _defaultSortDirection;
        if (_preferences.TryGetValue<DataGridSortPreference>(SortKey, out var sort)
            && Columns.FirstOrDefault(column => column.Id == sort.ColumnId) is { CanSort: true } storedColumn)
        {
            sortColumn = storedColumn;
            sortDirection = sort.Direction;
        }
        ApplySortState(sortColumn, sortDirection);
    }

    private void ApplySortState(DataGridColumnViewModel? column, ListSortDirection direction)
    {
        SortColumn = column;
        SortDirection = direction;
        foreach (var candidate in Columns)
            candidate.SortDirection = candidate == column ? direction : null;
        SortRows();
        RowsSorted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Writes to the preferences without reloading the layout from them in turn
    /// </summary>
    private void WritePreferences(Action write)
    {
        _isWritingPreferences = true;
        try
        {
            write();
        }
        finally
        {
            _isWritingPreferences = false;
        }
    }

    private void HandlePreferencesChanged(object? sender, UserPreferencesChangedEventArgs e)
    {
        // Eg. cleared by the user, or changed by another grid in the same context
        if (!_isWritingPreferences)
            LoadLayout();
    }

    private readonly IUserPreferences _preferences;
    private readonly DataGridColumnViewModel? _defaultSortColumn;
    private readonly ListSortDirection _defaultSortDirection;
    private bool _isSortingByHeaderEnabled = true;
    private bool _isWritingPreferences;
    private DataGridColumnViewModel? _sortColumn;
    private ListSortDirection _sortDirection;
}

/// <summary>
/// A <see cref="DataGridViewModel"/> of rows of type <typeparamref name="TRow"/>, kept in the grid's sort order
/// </summary>
public abstract class DataGridViewModel<TRow> : DataGridViewModel where TRow : class
{
    /// <summary>
    /// The rows in display order. Change them via <see cref="SetRows"/> only.
    /// </summary>
    public ObservableCollection<TRow> Rows { get; } = [];

    public override IEnumerable RowsSource => Rows;

    /// <summary>
    /// Shows exactly <paramref name="rows"/>, in the grid's sort order.
    /// Rows already shown stay the same instances in the collection, so their selection survives.
    /// </summary>
    /// <returns>The rows that are not shown anymore</returns>
    public List<TRow> SetRows(IEnumerable<TRow> rows)
    {
        _rowsInGivenOrder = rows.ToList();
        return Rows.SyncTo(OrderRows(_rowsInGivenOrder));
    }

    protected DataGridViewModel(IReadOnlyList<DataGridColumnViewModel<TRow>> columns, IUserPreferences preferences, DataGridColumnViewModel<TRow>? defaultSortColumn, ListSortDirection defaultSortDirection)
        : base(columns, preferences, defaultSortColumn, defaultSortDirection)
    {
    }

    protected override void SortRows()
    {
        // Also called by the base constructor, before the fields of this class are initialized
        if (_rowsInGivenOrder is not null)
            Rows.SyncTo(OrderRows(_rowsInGivenOrder));
    }

    private List<TRow> OrderRows(List<TRow> rows)
    {
        if (SortColumn is not DataGridColumnViewModel<TRow> { Comparison: { } comparison })
            return rows;
        // OrderBy is stable, so rows the comparison considers equal keep their given order
        var comparer = SortDirection == ListSortDirection.Ascending
            ? Comparer<TRow>.Create(comparison)
            : Comparer<TRow>.Create((first, second) => comparison(second, first));
        return rows.OrderBy(row => row, comparer).ToList();
    }

    private List<TRow>? _rowsInGivenOrder;
}

/// <summary>
/// Sort order as stored in the user preferences
/// </summary>
public sealed record DataGridSortPreference(string ColumnId, ListSortDirection Direction);
