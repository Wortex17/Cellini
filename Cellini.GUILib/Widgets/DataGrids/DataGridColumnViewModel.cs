using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.GUILib.Widgets.DataGrids;

/// <summary>
/// A column of a <see cref="DataGridViewModel"/>: what it shows, its default layout and its current, user-adjusted layout.
/// </summary>
/// <remarks>
/// The app sets the defaults when creating the column. <see cref="Width"/>, <see cref="IsVisible"/> and <see cref="SortDirection"/>
/// are only changed via the grid, which keeps them in the user preferences.
/// </remarks>
public abstract class DataGridColumnViewModel : ObservableObject
{
    /// <summary>
    /// Stable key of the column, used in the user preferences, eg. <c>name</c>. Unique within its grid.
    /// </summary>
    public string Id { get; }

    public string Header { get; }

    /// <summary>
    /// Property of a row shown as text, eg. <c>SizeText</c>. <c>null</c> if the client shows the column in a special way.
    /// </summary>
    public string? ValuePath { get; init; }

    public DataGridColumnAlignment Alignment { get; init; } = DataGridColumnAlignment.Start;

    /// <summary>
    /// Width in pixels unless the user resized the column
    /// </summary>
    public double DefaultWidth { get; }

    /// <summary>
    /// The user cannot make the column narrower than this
    /// </summary>
    public double MinWidth { get; init; } = 24;

    public bool IsVisibleByDefault { get; init; } = true;

    public double Width
    {
        get => _width;
        internal set => SetProperty(ref _width, value);
    }

    public bool IsVisible
    {
        get => _isVisible;
        internal set => SetProperty(ref _isVisible, value);
    }

    /// <summary>
    /// The direction the grid is sorted in by this column; <c>null</c> if the grid is not sorted by it
    /// </summary>
    public ListSortDirection? SortDirection
    {
        get => _sortDirection;
        internal set => SetProperty(ref _sortDirection, value);
    }

    public abstract bool CanSort { get; }

    protected DataGridColumnViewModel(string id, string header, double defaultWidth)
    {
        Id = id;
        Header = header;
        DefaultWidth = defaultWidth;
        _width = defaultWidth;
        _isVisible = true;
    }

    private double _width;
    private bool _isVisible;
    private ListSortDirection? _sortDirection;
}

/// <summary>
/// A <see cref="DataGridColumnViewModel"/> of rows of type <typeparamref name="TRow"/>
/// </summary>
public sealed class DataGridColumnViewModel<TRow>(string id, string header, double defaultWidth) : DataGridColumnViewModel(id, header, defaultWidth)
{
    /// <summary>
    /// Orders rows ascending by this column; <c>null</c> if the column cannot be sorted by.
    /// Descending order reverses it entirely, so the comparison should break ties itself.
    /// </summary>
    public Comparison<TRow>? Comparison { get; init; }

    public override bool CanSort => Comparison is not null;
}
