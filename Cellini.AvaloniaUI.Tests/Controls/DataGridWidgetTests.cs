using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Cellini.AvaloniaUI.Controls;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Widgets.DataGrids;

namespace Cellini.AvaloniaUI.Tests.Controls;

public class DataGridWidgetTests
{
    [Fact]
    public Task HeaderClick_SortsViaViewModelAndShowsNewOrder() => Headless.Run(() =>
    {
        using var viewModel = new TestGrid(new UserPreferences());
        viewModel.SetRows([new TestRow("b", 2), new TestRow("a", 3), new TestRow("c", 1)]);
        var grid = new DataGridWidget { DataContext = viewModel };
        var window = Headless.Show(grid);
        Assert.Equal(["a", "b", "c"], ShownNames(grid));

        window.Click(FindHeader(grid, "Number"));
        Assert.Equal(viewModel.NumberColumn, viewModel.SortColumn);
        Assert.Equal(["c", "b", "a"], ShownNames(grid));

        window.Click(FindHeader(grid, "Number"));
        Assert.Equal(ListSortDirection.Descending, viewModel.SortDirection);
        Assert.Equal(["a", "b", "c"], ShownNames(grid));
        window.Close();
    });

    [Fact]
    public Task HeaderClick_DoesNotSortWhenDisabled() => Headless.Run(() =>
    {
        using var viewModel = new TestGrid(new UserPreferences()) { IsSortingByHeaderEnabled = false };
        viewModel.SetRows([new TestRow("b", 2), new TestRow("a", 3)]);
        var grid = new DataGridWidget { DataContext = viewModel };
        var window = Headless.Show(grid);

        window.Click(FindHeader(grid, "Number"));

        Assert.Equal(viewModel.NameColumn, viewModel.SortColumn);
        Assert.Equal(["a", "b"], ShownNames(grid));
        window.Close();
    });

    [Fact]
    public Task ColumnResize_IsStoredOnceResizingPaused() => Headless.Run(async () =>
    {
        var preferences = new UserPreferences();
        using var viewModel = new TestGrid(preferences);
        var grid = new DataGridWidget { DataContext = viewModel };
        var window = Headless.Show(grid);

        // What dragging a column edge does
        grid.Columns[0].Width = new DataGridLength(250);
        Assert.Equal(200, viewModel.NameColumn.Width);

        Assert.True(await Headless.WaitUntilAsync(() => viewModel.NameColumn.Width == 250));
        using var restoredViewModel = new TestGrid(preferences);
        Assert.Equal(250, restoredViewModel.NameColumn.Width);
        window.Close();
    });

    [Fact]
    public Task ViewModelChanges_ApplyToColumns() => Headless.Run(() =>
    {
        using var viewModel = new TestGrid(new UserPreferences());
        var grid = new DataGridWidget { DataContext = viewModel };
        var window = Headless.Show(grid);

        viewModel.ResizeColumn(viewModel.NumberColumn, 120);
        viewModel.SetColumnVisible(viewModel.NoteColumn, false);
        Headless.Pump();

        Assert.Equal(120, grid.Columns[1].Width.Value);
        Assert.False(grid.Columns[2].IsVisible);
        window.Close();
    });

    private static List<string> ShownNames(DataGrid grid)
        => grid.FindVisible<DataGridRow>().Select(row => ((TestRow)row.DataContext!).Name).ToList();

    private static DataGridColumnHeader FindHeader(DataGrid grid, string header)
        => grid.FindVisible<DataGridColumnHeader>().Single(columnHeader => columnHeader.FindVisible<TextBlock>().Any(text => text.Text == header));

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
            new("name", "Name", 200) { ValuePath = nameof(TestRow.Name), Comparison = (first, second) => string.CompareOrdinal(first.Name, second.Name) },
            new("number", "Number", 80) { ValuePath = nameof(TestRow.Number), Comparison = (first, second) => first.Number.CompareTo(second.Number) },
            new("note", "Note", 100),
        ];
    }
}
