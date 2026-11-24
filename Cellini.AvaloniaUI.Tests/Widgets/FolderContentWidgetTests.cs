using System.IO.Abstractions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Cellini.AvaloniaUI.Threading;
using Cellini.AvaloniaUI.Widgets;
using Cellini.Core.Actions;
using Cellini.Core.Browsing;
using Cellini.Core.Desktop;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Widgets.FolderContent;
using Cellini.GUILib.Widgets.NodeActions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.AvaloniaUI.Tests.Widgets;

/// <summary>
/// Browses a temporary folder on disk with the real VFS. Files are opened and revealed by a recording shell, not the real one.
/// </summary>
public sealed class FolderContentWidgetTests : IDisposable
{
    public FolderContentWidgetTests()
    {
        _folder = Directory.CreateTempSubdirectory("cellini-tests-");
        Directory.CreateDirectory(Path.Combine(_folder.FullName, "alpha"));
        File.WriteAllText(Path.Combine(_folder.FullName, "beta.txt"), "");
        _browser = new FacetBrowser(new NodeStore(new VFSNodeProvider(new VirtualFileSystem(new FileSystem(), NullLogger<VirtualFileSystem>.Instance), NullLogger<VFSNodeProvider>.Instance),
            NullLogger<NodeStore>.Instance), NullLogger<FacetBrowser>.Instance);
        var resolver = NodeActionResolvers.CreateDefault(NullLoggerFactory.Instance, _shell);
        var context = new NodeActionContext(_browser, null);
        var runner = new NodeActionRunner(null, NullLogger<NodeActionRunner>.Instance);
        _selectionActions = new NodeActionsViewModel(resolver, context, runner, new AvaloniaUIDispatcher(), NullLogger<NodeActionsViewModel>.Instance);
        _locationActions = new NodeActionsViewModel(resolver, context, runner, new AvaloniaUIDispatcher(), NullLogger<NodeActionsViewModel>.Instance);
        _browser.LocationChanged += (_, _) => _locationActions.SetNodes(_browser.LocationNode is { } node ? [node] : []);
    }

    public void Dispose()
    {
        _selectionActions.Dispose();
        _locationActions.Dispose();
        _browser.Dispose();
        _folder.Delete(recursive: true);
    }

    [Fact]
    public Task Enter_OpensSelectedFolder() => Headless.Run(async () =>
    {
        var (window, widget, viewModel) = await ShowAsync();

        Select(widget, viewModel, "alpha");
        window.Press(Key.Enter, PhysicalKey.Enter);

        Assert.True(await Headless.WaitUntilAsync(() => IsAt(Path.Combine(_folder.FullName, "alpha"))));
        Assert.Empty(_shell.OpenedPaths);
        window.Close();
    });

    [Fact]
    public Task Enter_OpensFileWithDefaultApplication() => Headless.Run(async () =>
    {
        var (window, widget, viewModel) = await ShowAsync();

        Select(widget, viewModel, "beta.txt");
        window.Press(Key.Enter, PhysicalKey.Enter);

        Assert.True(await Headless.WaitUntilAsync(() => _shell.OpenedPaths.Count == 1));
        Assert.Equal([Path.Combine(_folder.FullName, "beta.txt")], _shell.OpenedPaths[0]);
        Assert.True(IsAt(_folder.FullName));
        window.Close();
    });

    [Fact]
    public Task RightClickOnItem_ShowsItsActions() => Headless.Run(async () =>
    {
        var (window, widget, viewModel) = await ShowAsync();
        var row = widget.FindVisible<DataGridRow>().Single(row => row.DataContext is FolderItemViewModel { Name: "beta.txt" });

        Headless.Click(row, MouseButton.Right);

        Assert.Equal(["beta.txt"], viewModel.SelectedItems.Select(item => item.Name));
        Assert.True(await Headless.WaitUntilAsync(() => FindMenuEntries(window).Count == 2));
        Assert.Equal(["Open with Test Editor", "Reveal in test shell"], FindMenuEntries(window).Select(entry => entry.Label));
        Assert.True(FindMenuEntries(window)[0].IsDefault);
        window.Close();
    });

    [Fact]
    public Task RightClickOnEmptySpace_ShowsLocationActions() => Headless.Run(async () =>
    {
        var (window, widget, _) = await ShowAsync();
        var grid = widget.FindVisible<DataGrid>().Single();
        var topLevel = TopLevel.GetTopLevel(grid)!;
        // Below the two rows
        var emptySpace = grid.TranslatePoint(new Point(grid.Bounds.Width / 2, grid.Bounds.Height - 20), topLevel)!.Value;

        topLevel.MouseMove(emptySpace);
        topLevel.MouseDown(emptySpace, MouseButton.Right);
        topLevel.MouseUp(emptySpace, MouseButton.Right);
        Headless.Pump();

        Assert.True(await Headless.WaitUntilAsync(() => FindMenuEntries(window).Count == 1));
        Assert.Equal(["Reveal in test shell"], FindMenuEntries(window).Select(entry => entry.Label));
        Headless.Click(window.FindVisible<MenuItem>().Single(), MouseButton.Left);
        Assert.True(await Headless.WaitUntilAsync(() => _shell.RevealedPaths.Count == 1));
        Assert.Equal([_folder.FullName], _shell.RevealedPaths[0]);
        window.Close();
    });

    private async Task<(Window Window, FolderContentWidget Widget, FolderContentViewModel ViewModel)> ShowAsync()
    {
        var viewModel = new FolderContentViewModel(_browser, new AvaloniaUIDispatcher(), new UserPreferences(), _selectionActions, _locationActions);
        var widget = new FolderContentWidget { DataContext = viewModel };
        var window = Headless.Show(widget);
        window.Closed += (_, _) => viewModel.Dispose();
        Assert.True(VFSPaths.TryFromNativePath(_folder.FullName, out var path));
        _ = _browser.NavigateAsync(path);
        Assert.True(await Headless.WaitUntilAsync(() => _browser.LocationNode is not null && !viewModel.IsLoading && viewModel.Items.Count == 2));
        return (window, widget, viewModel);
    }

    private static void Select(FolderContentWidget widget, FolderContentViewModel viewModel, string name)
    {
        var grid = widget.FindVisible<DataGrid>().Single();
        grid.SelectedItem = viewModel.Items.Single(item => item.Name == name);
        grid.Focus();
    }

    /// <returns>The entries of the open node action menu; popups are shown within the window, see Headless.BuildAvaloniaApp</returns>
    private static List<NodeActionMenuItemViewModel> FindMenuEntries(Window window)
    {
        Headless.Pump();
        return [.. window.FindVisible<MenuItem>().Select(entry => entry.Header).OfType<NodeActionMenuItemViewModel>()];
    }

    private bool IsAt(string nativePath)
        => VFSPaths.TryFromNativePath(nativePath, out var path) && path.Equals(_browser.LocationPath) && _browser.LocationNode is not null;

    /// <summary>
    /// Records what it is asked to open and reveal; <c>.txt</c> files open with "Test Editor"
    /// </summary>
    private sealed class RecordingDesktopShell : IDesktopShell
    {
        public List<IReadOnlyList<string>> OpenedPaths { get; } = [];

        public List<IReadOnlyList<string>> RevealedPaths { get; } = [];

        public string RevealLabel => "Reveal in test shell";

        public ValueTask<DesktopApplication?> GetDefaultApplicationAsync(string nativePath, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Path.GetExtension(nativePath) == ".txt" ? new DesktopApplication("Test Editor", null) : null);

        public Task OpenWithDefaultApplicationsAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default)
        {
            OpenedPaths.Add(nativePaths);
            return Task.CompletedTask;
        }

        public Task RevealAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default)
        {
            RevealedPaths.Add(nativePaths);
            return Task.CompletedTask;
        }
    }

    private readonly DirectoryInfo _folder;
    private readonly RecordingDesktopShell _shell = new();
    private readonly FacetBrowser _browser;
    private readonly NodeActionsViewModel _selectionActions;
    private readonly NodeActionsViewModel _locationActions;
}
