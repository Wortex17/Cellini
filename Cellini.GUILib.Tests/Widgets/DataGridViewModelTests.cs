using System.ComponentModel;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Widgets.DataGrids;

namespace Cellini.GUILib.Tests.Widgets;

public class DataGridViewModelTests
{
    [Fact]
    public void SortByHeader_StartsAscendingThenToggles()
    {
        using var grid = new TestGrid(new UserPreferences());
        grid.SetRows([new TestRow("b", 2), new TestRow("a", 3), new TestRow("c", 1)]);

        grid.SortByHeader(grid.NumberColumn);
        Assert.Equal(["c", "b", "a"], grid.Rows.Select(row => row.Name));
        grid.SortByHeader(grid.NumberColumn);
        Assert.Equal(["a", "b", "c"], grid.Rows.Select(row => row.Name));
        Assert.Equal(ListSortDirection.Descending, grid.NumberColumn.SortDirection);
        Assert.Null(grid.NameColumn.SortDirection);
    }

    [Fact]
    public void SortByHeader_DoesNothingWhenDisabledOrNotSortable()
    {
        using var grid = new TestGrid(new UserPreferences());
        grid.SetRows([new TestRow("b", 2), new TestRow("a", 3)]);

        grid.SortByHeader(grid.NoteColumn);
        grid.IsSortingByHeaderEnabled = false;
        grid.SortByHeader(grid.NumberColumn);

        Assert.Equal(grid.NameColumn, grid.SortColumn);
        Assert.Equal(["a", "b"], grid.Rows.Select(row => row.Name));
    }

    [Fact]
    public void Layout_IsStoredAndRestored()
    {
        var preferences = new UserPreferences();
        using (var grid = new TestGrid(preferences))
        {
            grid.ResizeColumn(grid.NameColumn, 250);
            grid.SetColumnVisible(grid.NoteColumn, false);
            grid.SortBy(grid.NumberColumn, ListSortDirection.Descending);
        }

        using var restoredGrid = new TestGrid(preferences);

        Assert.Equal(250, restoredGrid.NameColumn.Width);
        Assert.False(restoredGrid.NoteColumn.IsVisible);
        Assert.Equal(restoredGrid.NumberColumn, restoredGrid.SortColumn);
        Assert.Equal(ListSortDirection.Descending, restoredGrid.SortDirection);
    }

    [Fact]
    public void Layout_StoresNoDefaultsAndRespectsMinWidth()
    {
        var preferences = new UserPreferences();
        using var grid = new TestGrid(preferences);

        grid.ResizeColumn(grid.NameColumn, 250);
        grid.ResizeColumn(grid.NameColumn, grid.NameColumn.DefaultWidth);
        grid.ResizeColumn(grid.NumberColumn, 1);
        grid.SortBy(grid.NumberColumn, ListSortDirection.Ascending);
        grid.SortBy(grid.NameColumn, ListSortDirection.Ascending);

        Assert.Equal(grid.NumberColumn.MinWidth, grid.NumberColumn.Width);
        Assert.Equal(["columns.number.width"], preferences.GetKeys());
    }

    [Fact]
    public void ClearingPreferences_ResetsLayoutAndOrder()
    {
        var preferences = new UserPreferences();
        using var grid = new TestGrid(preferences);
        grid.SetRows([new TestRow("b", 1), new TestRow("a", 2)]);
        grid.ResizeColumn(grid.NameColumn, 250);
        grid.SetColumnVisible(grid.NoteColumn, false);
        grid.SortBy(grid.NumberColumn, ListSortDirection.Ascending);

        preferences.Clear();

        Assert.Equal(grid.NameColumn.DefaultWidth, grid.NameColumn.Width);
        Assert.True(grid.NoteColumn.IsVisible);
        Assert.Equal(grid.NameColumn, grid.SortColumn);
        Assert.Equal(["a", "b"], grid.Rows.Select(row => row.Name));
    }

    [Fact]
    public void Layout_IgnoresStoredUnknownSortColumn()
    {
        var preferences = new UserPreferences();
        preferences.SetValue("sort", new DataGridSortPreference("removed", ListSortDirection.Descending));

        using var grid = new TestGrid(preferences);

        Assert.Equal(grid.NameColumn, grid.SortColumn);
        Assert.Equal(ListSortDirection.Ascending, grid.SortDirection);
    }

    private sealed record TestRow(string Name, int Number);

    private sealed class TestGrid : DataGridViewModel<TestRow>
    {
        public DataGridColumnViewModel<TestRow> NameColumn => (DataGridColumnViewModel<TestRow>)Columns[0];

        public DataGridColumnViewModel<TestRow> NumberColumn => (DataGridColumnViewModel<TestRow>)Columns[1];

        public DataGridColumnViewModel<TestRow> NoteColumn => (DataGridColumnViewModel<TestRow>)Columns[2];

        public TestGrid(IUserPreferences preferences)
            : this(CreateColumns(), preferences)
        {
        }

        private TestGrid(DataGridColumnViewModel<TestRow>[] columns, IUserPreferences preferences)
            : base(columns, preferences, columns[0], ListSortDirection.Ascending)
        {
        }

        private static DataGridColumnViewModel<TestRow>[] CreateColumns() =>
        [
            new("name", "Name", 200) { Comparison = (first, second) => string.CompareOrdinal(first.Name, second.Name) },
            new("number", "Number", 80) { MinWidth = 40, Comparison = (first, second) => first.Number.CompareTo(second.Number) },
            new("note", "Note", 100),
        ];
    }
}
