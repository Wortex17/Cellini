using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Cellini.AvaloniaUI.Threading;
using Cellini.AvaloniaUI.Widgets;
using Cellini.Core.Actions;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.VFS;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Widgets.FolderContent;
using Cellini.GUILib.Widgets.NodeActions;
using Cellini.RT;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.AvaloniaUI.Tests.Widgets;

/// <summary>
/// Browses into a zip file in a temporary folder on disk, with the default composition, which includes the archive provider
/// </summary>
public sealed class ArchiveFolderContentWidgetTests : IDisposable
{
    public ArchiveFolderContentWidgetTests()
    {
        _folder = Directory.CreateTempSubdirectory("cellini-tests-");
        using (var archive = ZipFile.Open(Path.Combine(_folder.FullName, "a.zip"), ZipArchiveMode.Create))
        {
            using (var writer = new StreamWriter(archive.CreateEntry("sub/x.txt").Open()))
                writer.Write("12345");
            using (var writer = new StreamWriter(archive.CreateEntry("readme.md").Open()))
                writer.Write("hi");
        }
        _coreServices = new CoreServices(new CoreServicesOptions { CreateDesktopShell = _ => null }, NullLoggerFactory.Instance);
        _browser = new FacetBrowser(_coreServices.NodeGraph, NullLogger<FacetBrowser>.Instance, FacetFilter.Of(FsFacetData.Facet));
        var context = new NodeActionContext(_browser, null);
        var runner = new NodeActionRunner(null, NullLogger<NodeActionRunner>.Instance);
        _selectionActions = new NodeActionsViewModel(_coreServices.ActionResolver, context, runner, new AvaloniaUIDispatcher(), NullLogger<NodeActionsViewModel>.Instance);
        _locationActions = new NodeActionsViewModel(_coreServices.ActionResolver, context, runner, new AvaloniaUIDispatcher(), NullLogger<NodeActionsViewModel>.Instance);
    }

    public void Dispose()
    {
        _selectionActions.Dispose();
        _locationActions.Dispose();
        _browser.Dispose();
        _coreServices.Dispose();
        _folder.Delete(recursive: true);
    }

    [Fact]
    public Task EnterOnZip_ShowsItsEntries_AndEnterOnFolderGoesDeeper() => Headless.Run(async () =>
    {
        var (window, widget, viewModel) = await ShowAsync();

        Select(widget, viewModel, "a.zip");
        window.Press(Key.Enter, PhysicalKey.Enter);
        Assert.True(await Headless.WaitUntilAsync(() => _browser.LocationPath == _folderPath.Append("a.zip", ArchiveFacet) && IsShowing(viewModel, 2)));

        Assert.Null(viewModel.ErrorPage);
        Assert.Equal(["sub", "readme.md"], viewModel.Items.Select(item => item.Name));
        var sub = viewModel.Items.Single(item => item.Name == "sub");
        Assert.True(sub.IsContainer);
        Assert.Equal(EntryTypeDescriptions.Folder, sub.TypeText);
        var readme = viewModel.Items.Single(item => item.Name == "readme.md");
        Assert.Equal("MD File", readme.TypeText);
        Assert.Equal(2, readme.Size);

        Select(widget, viewModel, "sub");
        window.Press(Key.Enter, PhysicalKey.Enter);
        Assert.True(await Headless.WaitUntilAsync(() => _browser.LocationPath == _folderPath.Append("a.zip", ArchiveFacet).Append("sub") && IsShowing(viewModel, 1)));
        Assert.Equal("x.txt", Assert.Single(viewModel.Items).Name);
        window.Close();
    });

    [Fact]
    public Task FileInZip_ShowsFilePage() => Headless.Run(async () =>
    {
        var (window, _, viewModel) = await ShowAsync();

        _ = _browser.NavigateAsync(_folderPath.Append("a.zip", ArchiveFacet).Append("readme.md"));

        Assert.True(await Headless.WaitUntilAsync(() => _browser.LocationNode is not null && viewModel.ErrorPage is not null));
        Assert.Equal("This is a file", viewModel.ErrorPage!.Title);
        window.Close();
    });

    private async Task<(Window Window, FolderContentWidget Widget, FolderContentViewModel ViewModel)> ShowAsync()
    {
        var viewModel = new FolderContentViewModel(_browser, new AvaloniaUIDispatcher(), new UserPreferences(), _selectionActions, _locationActions);
        var widget = new FolderContentWidget { DataContext = viewModel };
        var window = Headless.Show(widget);
        window.Closed += (_, _) => viewModel.Dispose();
        // The graph is strict about casing, and the temp folder may be given in another casing than the actual one
        Assert.True(VFSPath.TryFromNativePath(_folder.FullName, out var folderPath));
        _folderPath = await _coreServices.PathCasingResolver.ResolveCasingAsync(VFSNodePaths.ToNodePath(folderPath));
        _ = _browser.NavigateAsync(_folderPath);
        Assert.True(await Headless.WaitUntilAsync(() => IsShowing(viewModel, 1)));
        return (window, widget, viewModel);
    }

    private bool IsShowing(FolderContentViewModel viewModel, int itemCount)
    {
        return _browser.LocationNode is not null && !viewModel.IsLoading && viewModel.Items.Count == itemCount;
    }

    private static void Select(FolderContentWidget widget, FolderContentViewModel viewModel, string name)
    {
        var grid = widget.FindVisible<DataGrid>().Single();
        grid.SelectedItem = viewModel.Items.Single(item => item.Name == name);
        grid.Focus();
    }

    private const string ArchiveFacet = "archive";

    private readonly DirectoryInfo _folder;
    private readonly CoreServices _coreServices;
    private readonly FacetBrowser _browser;
    private readonly NodeActionsViewModel _selectionActions;
    private readonly NodeActionsViewModel _locationActions;
    private NodePath _folderPath = NodePath.Root;
}
