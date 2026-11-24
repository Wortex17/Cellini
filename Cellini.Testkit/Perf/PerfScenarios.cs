using System.ComponentModel;
using Cellini.GUILib.Widgets.DataGrids;
using Cellini.GUILib.Widgets.FolderContent;

namespace Cellini.Testkit.Perf;

/// <summary>
/// Every perf scenario, run by the perf checks of all clients. Add new ones here.
/// </summary>
public static class PerfScenarios
{
    /// <summary>
    /// Most item views a virtualizing list should hold, even on a large screen
    /// </summary>
    public const int MaxRealizedItemCount = 300;

    public static IReadOnlyList<PerfScenario> All { get; } =
    [
        new("folder-content/open", "Opens a folder of 50,000 files", OpenHugeFolderAsync),
        new("folder-content/navigate-away-and-back", "Leaves the huge folder for a small one and comes back", NavigateAwayAndBackAsync),
        new("folder-content/sort", "Sorts the huge folder by every column, both directions", SortHugeFolderAsync),
        new("folder-content/scroll", "Scrolls the huge folder to its end and back", ScrollHugeFolderAsync),
        new("folder-content/select-all", "Selects every item of the huge folder", SelectAllInHugeFolderAsync),
        new("folder-content/view-mode", "Switches the huge folder to icons and back to details", SwitchViewModeOfHugeFolderAsync),
        new("folder-content/change-while-open", "Adds 500 and removes 500 files while the huge folder is open, like a watcher reports them", ChangeHugeFolderWhileOpenAsync),
        new("folder-tree/many-folders", "Opens a folder with 5,000 subfolders, which the tree reveals and expands", OpenManyFoldersAsync),
    ];

    private static int HugeItemCount(PerfScenarioRun run) => run.Scale.Count(PerfTrees.HugeFileCount) + PerfTrees.HugeFolderCount;

    private static int ManyFoldersItemCount(PerfScenarioRun run) => run.Scale.Count(PerfTrees.ManyFoldersFolderCount) + PerfTrees.ManyFoldersFileCount;

    private static async Task OpenHugeFolderAsync(PerfScenarioRun run)
    {
        var itemCount = HugeItemCount(run);
        await run.MeasureAsync("open", () => run.Browser.NavigateAsync(PerfTrees.HugePath), () => run.IsShowing(PerfTrees.HugePath, itemCount));
        run.CheckRealizedFolderContentItems(MaxRealizedItemCount, "After opening");
    }

    private static async Task NavigateAwayAndBackAsync(PerfScenarioRun run)
    {
        var itemCount = HugeItemCount(run);
        if (!await run.OpenAsync(PerfTrees.HugePath, itemCount))
            return;
        await run.MeasureAsync("to-small", () => run.Browser.NavigateAsync(PerfTrees.SmallPath), () => run.IsShowing(PerfTrees.SmallPath, PerfTrees.SmallFileCount));
        await run.MeasureAsync("back-to-huge", () => run.Browser.Browser.GoBackAsync(), () => run.IsShowing(PerfTrees.HugePath, itemCount));
    }

    private static async Task SortHugeFolderAsync(PerfScenarioRun run)
    {
        if (!await run.OpenAsync(PerfTrees.HugePath, HugeItemCount(run)))
            return;
        var grid = run.Browser.FolderContent.Grid;
        // Starts sorted by name, ascending
        foreach (var column in new[] { grid.NameColumn, grid.ModifiedColumn, grid.TypeColumn, grid.SizeColumn })
        {
            foreach (var direction in new[] { ListSortDirection.Descending, ListSortDirection.Ascending })
            {
                var step = $"by-{column.Id}-{(direction == ListSortDirection.Ascending ? "ascending" : "descending")}";
                await run.MeasureAsync(step, () => grid.SortBy(column, direction), () => IsSortedBy(grid, column, direction));
            }
        }
        run.CheckRealizedFolderContentItems(MaxRealizedItemCount, "After sorting");
    }

    private static bool IsSortedBy(DataGridViewModel grid, DataGridColumnViewModel column, ListSortDirection direction)
        => grid.SortColumn == column && grid.SortDirection == direction;

    private static async Task ScrollHugeFolderAsync(PerfScenarioRun run)
    {
        if (!await run.OpenAsync(PerfTrees.HugePath, HugeItemCount(run)))
            return;
        await run.MeasureAsync("to-end", run.Client.ScrollFolderContentToEndAsync, () => true);
        run.CheckRealizedFolderContentItems(MaxRealizedItemCount, "At the end");
        await run.MeasureAsync("to-start", run.Client.ScrollFolderContentToStartAsync, () => true);
        run.CheckRealizedFolderContentItems(MaxRealizedItemCount, "Back at the start");
    }

    private static async Task SelectAllInHugeFolderAsync(PerfScenarioRun run)
    {
        var itemCount = HugeItemCount(run);
        if (!await run.OpenAsync(PerfTrees.HugePath, itemCount))
            return;
        await run.MeasureAsync("select-all", run.Client.SelectAllFolderContent, () => run.Browser.FolderContent.SelectedCount == itemCount);
    }

    private static async Task SwitchViewModeOfHugeFolderAsync(PerfScenarioRun run)
    {
        if (!await run.OpenAsync(PerfTrees.HugePath, HugeItemCount(run)))
            return;
        var content = run.Browser.FolderContent;
        if (await run.MeasureAsync("to-icons", () => content.ViewMode = FolderContentViewMode.Icons, () => content.IsIconsView))
            run.CheckRealizedFolderContentItems(MaxRealizedItemCount, "In the icons view");
        await run.MeasureAsync("to-details", () => content.ViewMode = FolderContentViewMode.Details, () => content.IsDetailsView);
        run.CheckRealizedFolderContentItems(MaxRealizedItemCount, "Back in the details view");
    }

    private static async Task ChangeHugeFolderWhileOpenAsync(PerfScenarioRun run)
    {
        var itemCount = HugeItemCount(run);
        if (!await run.OpenAsync(PerfTrees.HugePath, itemCount))
            return;
        var content = run.Browser.FolderContent;
        var firstItem = content.Items[0];
        // Includes the store's invalidation delay, which debounces bursts of changes
        await run.MeasureAsync("add-and-remove-1000", () => run.Provider.ChangeFiles(PerfTrees.HugePath, addCount: 500, removeCount: 500),
            () => content.Items.Count == itemCount && content.Items.Any(item => item.Name.StartsWith("added_", StringComparison.Ordinal)));
        run.Check(content.Items.Contains(firstItem), "The first folder was replaced by a new item view instead of being kept");
    }

    private static async Task OpenManyFoldersAsync(PerfScenarioRun run)
    {
        var itemCount = ManyFoldersItemCount(run);
        var folderCount = run.Scale.Count(PerfTrees.ManyFoldersFolderCount);
        var tree = run.Browser.FolderTree;
        if (!await run.MeasureAsync("open", () => run.Browser.NavigateAsync(PerfTrees.ManyFoldersPath),
                () => run.IsShowing(PerfTrees.ManyFoldersPath, itemCount) && tree.SelectedItem?.Node?.Path == PerfTrees.ManyFoldersPath))
            return;
        // The tree reveals the location, but only expands its ancestors
        var selectedItem = tree.SelectedItem!;
        await run.MeasureAsync("expand-in-tree", () => selectedItem.IsExpanded = true, () => selectedItem.Children.Count == folderCount);
        var realizedTreeItemCount = run.Client.CountRealizedFolderTreeItems();
        run.Check(realizedTreeItemCount <= MaxRealizedItemCount, $"The folder tree holds {realizedTreeItemCount} item views, expected at most {MaxRealizedItemCount}");
    }
}
