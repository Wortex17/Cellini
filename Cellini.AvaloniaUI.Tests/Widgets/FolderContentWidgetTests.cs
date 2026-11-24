using System.IO.Abstractions;
using Avalonia.Controls;
using Avalonia.Input;
using Cellini.AvaloniaUI.Threading;
using Cellini.AvaloniaUI.Widgets;
using Cellini.Core.Browsing;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Widgets.FolderContent;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.AvaloniaUI.Tests.Widgets;

/// <summary>
/// Browses a temporary folder on disk with the real VFS
/// </summary>
public sealed class FolderContentWidgetTests : IDisposable
{
    public FolderContentWidgetTests()
    {
        _folder = Directory.CreateTempSubdirectory("cellini-tests-");
        Directory.CreateDirectory(Path.Combine(_folder.FullName, "alpha"));
        File.WriteAllText(Path.Combine(_folder.FullName, "beta.txt"), "");
    }

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public Task Enter_OpensSelectedFolder() => Headless.Run(async () =>
    {
        using var browser = new FacetBrowser(new NodeStore(new VFSNodeProvider(new VirtualFileSystem(new FileSystem(), NullLogger<VirtualFileSystem>.Instance), NullLogger<VFSNodeProvider>.Instance), NullLogger<NodeStore>.Instance), NullLogger<FacetBrowser>.Instance);
        using var viewModel = new FolderContentViewModel(browser, new AvaloniaUIDispatcher(), new UserPreferences());
        var widget = new FolderContentWidget { DataContext = viewModel };
        var window = Headless.Show(widget);
        await NavigateAsync(browser, viewModel, _folder.FullName);

        var grid = widget.FindVisible<DataGrid>().Single();
        grid.SelectedItem = viewModel.Items.Single(item => item.Name == "alpha");
        grid.Focus();
        window.Press(Key.Enter, PhysicalKey.Enter);

        Assert.True(await Headless.WaitUntilAsync(() => IsAt(browser, Path.Combine(_folder.FullName, "alpha"))));
        window.Close();
    });

    [Fact]
    public Task Enter_OnFileStaysInFolder() => Headless.Run(async () =>
    {
        using var browser = new FacetBrowser(new NodeStore(new VFSNodeProvider(new VirtualFileSystem(new FileSystem(), NullLogger<VirtualFileSystem>.Instance), NullLogger<VFSNodeProvider>.Instance), NullLogger<NodeStore>.Instance), NullLogger<FacetBrowser>.Instance);
        using var viewModel = new FolderContentViewModel(browser, new AvaloniaUIDispatcher(), new UserPreferences());
        var widget = new FolderContentWidget { DataContext = viewModel };
        var window = Headless.Show(widget);
        await NavigateAsync(browser, viewModel, _folder.FullName);

        var grid = widget.FindVisible<DataGrid>().Single();
        grid.SelectedItem = viewModel.Items.Single(item => item.Name == "beta.txt");
        grid.Focus();
        window.Press(Key.Enter, PhysicalKey.Enter);
        await Headless.WaitAsync(TimeSpan.FromMilliseconds(200));

        Assert.True(IsAt(browser, _folder.FullName));
        window.Close();
    });

    private static async Task NavigateAsync(FacetBrowser browser, FolderContentViewModel viewModel, string nativePath)
    {
        Assert.True(VFSPaths.TryFromNativePath(nativePath, out var path));
        _ = browser.NavigateAsync(path);
        Assert.True(await Headless.WaitUntilAsync(() => browser.LocationNode is not null && !viewModel.IsLoading && viewModel.Items.Count == 2));
    }

    private static bool IsAt(FacetBrowser browser, string nativePath)
        => VFSPaths.TryFromNativePath(nativePath, out var path) && path.Equals(browser.LocationPath) && browser.LocationNode is not null;

    private readonly DirectoryInfo _folder;
}
