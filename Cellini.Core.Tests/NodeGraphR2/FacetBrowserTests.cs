using Cellini.Core.NodeGraphR2;
using Cellini.Core.NodeGraphR2.FileSystem;
using Cellini.Core.Tests.VFS;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.NodeGraphR2;

// The browser on a graph with the VFS providers, on a mock file system. Changesets are applied directly instead of through watchers
public sealed class FacetBrowserTests : IDisposable
{
    public FacetBrowserTests()
    {
        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a/sub/deep"));
        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("b"));
        _vfs = new VirtualFileSystem(_fileSystem, NullLogger<VirtualFileSystem>.Instance);
        _graph = new NodeGraph(
            new VFSCanonicalNodeProvider(_vfs, NullLogger<VFSCanonicalNodeProvider>.Instance),
            new FacetProviderLocator([new FsFacetProvider(NullLogger<FsFacetProvider>.Instance)]),
            _vfs,
            NullLogger<NodeGraph>.Instance);
        _browser = new FacetBrowser(_graph, NullLogger<FacetBrowser>.Instance);
    }

    [Fact]
    public async Task Navigate_PinsAndMaterializesLocation()
    {
        await _browser.NavigateAsync(PathOf("a"));
        await _graph.CleanUpAsync();

        var location = Assert.IsAssignableFrom<ICNode>(_browser.LocationNode);
        Assert.False(location.IsDetached);
        Assert.True(Assert.IsType<FsFacetData>(location.GetFNode("fs")!.Data).IsContainer);
        Assert.Null(_browser.LocationError);
        Assert.False(_browser.IsMaterializingLocation);
    }

    [Fact]
    public async Task Navigate_ToMissingPath_ShowsNotFoundAndKeepsNothing()
    {
        await _browser.NavigateAsync(PathOf("a/missing"));
        await _graph.CleanUpAsync();

        Assert.Null(_browser.LocationNode);
        Assert.Equal(NodeErrorKind.NotFound, _browser.LocationError?.Kind);
        Assert.Equal(PathOf("a/missing"), _browser.LocationPath);
        Assert.Null(_graph.TryGetNode(PathOf("a/missing")));
    }

    [Fact]
    public async Task Navigate_ToRoot_ShowsVirtualRoot()
    {
        await _browser.NavigateAsync(NodePath.Root);

        Assert.Same(_graph.Root, _browser.LocationNode);
        Assert.Null(_browser.LocationError);
        Assert.False(_browser.CanGoUp);
    }

    [Fact]
    public async Task NavigateAway_ReleasesPreviousLocation()
    {
        await _browser.NavigateAsync(PathOf("a"));
        var a = _browser.LocationNode!;

        await _browser.NavigateAsync(PathOf("b"));
        await _graph.CleanUpAsync();

        Assert.True(a.IsDetached);
        Assert.False(_browser.LocationNode!.IsDetached);
    }

    [Fact]
    public async Task History_GoesBackForwardAndUp()
    {
        await _browser.NavigateAsync(PathOf("a"));
        await _browser.NavigateAsync(PathOf("a/sub"));
        await _browser.NavigateAsync(PathOf("a/sub/deep"));

        await _browser.GoBackAsync(2);
        Assert.Equal(PathOf("a"), _browser.LocationNode!.Path);
        Assert.False(_browser.CanGoBack);

        await _browser.GoForwardAsync();
        Assert.Equal(PathOf("a/sub"), _browser.LocationPath);

        await _browser.GoUpAsync();
        Assert.Equal(PathOf("a"), _browser.LocationPath);
        Assert.False(_browser.CanGoForward);
        Assert.Equal([PathOf("a/sub"), PathOf("a")], _browser.CaptureHistory()!.Back);
    }

    [Fact]
    public async Task RestoreHistory_ShowsItsLocation()
    {
        await _browser.NavigateAsync(PathOf("a"));
        await _browser.NavigateAsync(PathOf("b"));
        using var copy = new FacetBrowser(_graph, NullLogger<FacetBrowser>.Instance);

        await copy.RestoreHistoryAsync(_browser.CaptureHistory()!);

        Assert.Equal(PathOf("b"), copy.LocationNode!.Path);
        Assert.Equal([PathOf("a")], copy.CaptureHistory()!.Back);
    }

    [Fact]
    public async Task Navigate_IntoChild_SurvivesWidgetDroppingTheParentExpansion()
    {
        await _browser.NavigateAsync(PathOf("a"));
        var location = (ICNode)_browser.LocationNode!;
        var expansion = _graph.Pin(location.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await WaitUntilAsync(() => location.ChildrenState == ChildrenListingState.Listed);
        // Like the folder content widget, which drops its expansion once the location changes
        _browser.LocationChanged += (_, _) => expansion.Dispose();

        await _browser.NavigateAsync(PathOf("a/sub"));

        Assert.Null(_browser.LocationError);
        Assert.Equal(PathOf("a/sub"), _browser.LocationNode?.Path);
    }

    [Fact]
    public async Task Refresh_ListsExpandedLocationAgain()
    {
        await _browser.NavigateAsync(PathOf("b"));
        var location = (ICNode)_browser.LocationNode!;
        using var expansion = _graph.Pin(location.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await WaitUntilAsync(() => location.ChildrenState == ChildrenListingState.Listed);

        // No watcher event, as if it was missed
        _fileSystem.Mock.AddFile(TestFileSystem.NativePath("b/new.txt"), new("1"));
        await _browser.RefreshAsync();
        await WaitUntilAsync(() => location.Children.Count == 1 && location.ChildrenState == ChildrenListingState.Listed);

        Assert.Equal("new.txt", Assert.Single(location.Children).Name);
    }

    [Fact]
    public async Task Refresh_MaterializesFailedLocationAgain()
    {
        await _browser.NavigateAsync(PathOf("c"));
        Assert.NotNull(_browser.LocationError);

        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("c"));
        await _browser.RefreshAsync();

        Assert.Equal(PathOf("c"), _browser.LocationNode?.Path);
        Assert.Null(_browser.LocationError);
    }

    [Fact]
    public async Task DeletedLocation_ShowsNotFound()
    {
        await _browser.NavigateAsync(PathOf("a/sub/deep"));

        _fileSystem.Mock.Directory.Delete(TestFileSystem.NativePath("a/sub/deep"));
        await _graph.ApplyChangesetAsync(new NodeChangeset { Deleted = [PathOf("a/sub/deep")] });
        await WaitUntilAsync(() => _browser.LocationError is not null);

        Assert.Null(_browser.LocationNode);
        Assert.Equal(NodeErrorKind.NotFound, _browser.LocationError!.Kind);
    }

    [Fact]
    public async Task RenamedAncestor_MovesLocationAndHistory()
    {
        await _browser.NavigateAsync(PathOf("a/sub"));
        await _browser.NavigateAsync(PathOf("a/sub/deep"));

        _fileSystem.Mock.Directory.Move(TestFileSystem.NativePath("a/sub"), TestFileSystem.NativePath("a/moved"));
        await _graph.ApplyChangesetAsync(new NodeChangeset { Renamed = [new(PathOf("a/sub"), PathOf("a/moved"))] });
        await WaitUntilAsync(() => _browser.LocationNode is { IsDetached: false } node && node.Path == PathOf("a/moved/deep") && !_browser.IsMaterializingLocation);

        Assert.Equal(PathOf("a/moved/deep"), _browser.LocationPath);
        Assert.Null(_browser.LocationError);
        Assert.Equal([PathOf("a/moved")], _browser.CaptureHistory()!.Back);
    }

    [Fact]
    public async Task Navigate_RejectsSugarPaths()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _browser.NavigateAsync(NodePath.Parse("music://album")));
    }

    public void Dispose()
    {
        _browser.Dispose();
        _graph.Dispose();
        _vfs.Dispose();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (condition())
                return;
            await Task.Delay(10);
        }
        Assert.Fail("The condition was not met in time.");
    }

    private static NodePath PathOf(string relativePath)
    {
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath(relativePath), out var vfsPath));
        return VFSNodePaths.ToNodePath(vfsPath);
    }

    private readonly TestFileSystem _fileSystem = new();
    private readonly VirtualFileSystem _vfs;
    private readonly NodeGraph _graph;
    private readonly FacetBrowser _browser;
}
