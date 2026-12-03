using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.Tests.VFS;
using Cellini.Core.VFS;
using Cellini.Core.VFS.Watching;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.Graph.FileSystem;

// The VFS backed cnode provider and the fs facet provider in a graph, on a mock file system with watchers fired by hand
public sealed class VFSProvidersTests : IDisposable
{
    public VFSProvidersTests()
    {
        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        _vfs = new VirtualFileSystem(_fileSystem, NullLogger<VirtualFileSystem>.Instance);
        var canonical = new VFSCanonicalNodeProvider(_vfs, NullLogger<VFSCanonicalNodeProvider>.Instance);
        var fs = new FsFacetProvider(NullLogger<FsFacetProvider>.Instance);
        _graph = new NodeGraph(canonical, new FacetProviderLocator([fs]), _vfs, NullLogger<NodeGraph>.Instance);
        _graph.ChangesetApplied += (_, _) => Interlocked.Increment(ref _appliedCount);
    }

    [Fact]
    public async Task Expansion_ListsFilesWithFsData()
    {
        AddFile("a/b.txt", "123");
        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a/sub"));

        var folder = await ExpandAsync("a", new ExpansionQuery(FacetFilter.Of("fs")));

        var file = folder.Children.Single(child => child.Name == "b.txt");
        var data = Assert.IsType<FsFacetData>(file.GetFNode("fs")!.Data);
        Assert.Equal(3, data.Entry.Size);
        Assert.False(data.IsContainer);
        Assert.True(((FsFacetData)folder.Children.Single(child => child.Name == "sub").GetFNode("fs")!.Data).IsContainer);
    }

    [Fact]
    public async Task Expansion_WithFoldersOnly_ListsContainers()
    {
        AddFile("a/b.txt", "123");
        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a/sub"));

        var folder = await ExpandAsync("a", new ExpansionQuery(FacetFilter.Of("fs"), VFSCanonicalNodeProvider.FoldersOnly));

        Assert.Equal("sub", Assert.Single(folder.Children).Name);
    }

    [Fact]
    public async Task CreatedFile_IsAddedWithFsFromFacetProvider()
    {
        var folder = await ExpandAsync("a", new ExpansionQuery(FacetFilter.Of("fs")));

        AddFile("a/new.txt", "12345");
        await RaiseAndWaitAsync(watcher => watcher.Raise(WatcherChangeTypes.Created, "new.txt"));

        var file = Assert.Single(folder.Children);
        Assert.Equal(5, ((FsFacetData)file.GetFNode("fs")!.Data).Entry.Size);
    }

    [Fact]
    public async Task DeletedFile_IsRemoved()
    {
        AddFile("a/b.txt", "123");
        var folder = await ExpandAsync("a", new ExpansionQuery(FacetFilter.Of("fs")));
        var file = Assert.Single(folder.Children);

        _fileSystem.Mock.RemoveFile(TestFileSystem.NativePath("a/b.txt"));
        await RaiseAndWaitAsync(watcher => watcher.Raise(WatcherChangeTypes.Deleted, "b.txt"));

        Assert.True(file.IsDetached);
        Assert.Empty(folder.Children);
    }

    [Fact]
    public async Task RenamedFile_IsMoved()
    {
        AddFile("a/b.txt", "123");
        var folder = await ExpandAsync("a", new ExpansionQuery(FacetFilter.Of("fs")));
        var file = Assert.Single(folder.Children);

        _fileSystem.Mock.File.Move(TestFileSystem.NativePath("a/b.txt"), TestFileSystem.NativePath("a/c.txt"));
        await RaiseAndWaitAsync(watcher => watcher.RaiseRenamed("b.txt", "c.txt"));

        Assert.False(file.IsDetached);
        Assert.Equal("c.txt", file.Name);
    }

    [Fact]
    public async Task ChangedFile_IsRematerialized()
    {
        AddFile("a/b.txt", "123");
        var folder = await ExpandAsync("a", new ExpansionQuery(FacetFilter.Of("fs")));
        var fsNode = Assert.Single(folder.Children).GetFNode("fs")!;

        AddFile("a/b.txt", "1234567");
        await RaiseAndWaitAsync(watcher => watcher.Raise(WatcherChangeTypes.Changed, "b.txt"));

        Assert.Same(fsNode, Assert.Single(folder.Children).GetFNode("fs"));
        Assert.Equal(7, ((FsFacetData)fsNode.Data).Entry.Size);
    }

    [Fact]
    public async Task OverflowedWatcher_ListsFolderAgain()
    {
        var folder = await ExpandAsync("a", new ExpansionQuery(FacetFilter.Of("fs")));

        AddFile("a/unseen.txt", "1");
        await RaiseAndWaitAsync(watcher => watcher.RaiseError());
        await WaitUntilAsync(() => folder.Children.Count == 1 && folder.ChildrenState == ChildrenListingState.Listed);

        Assert.Equal("unseen.txt", Assert.Single(folder.Children).Name);
    }

    [Fact]
    public async Task StoppedExpansion_DisposesWatch()
    {
        var folderPin = _graph.Pin(PathOf("a"), FacetFilter.Of("fs"));
        await _graph.MaterializeAsync(PathOf("a"), FacetFilter.Of("fs"));
        var folder = (ICNode)_graph.TryGetNode(PathOf("a"))!;
        var expansion = _graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await WaitUntilAsync(() => folder.ChildrenState == ChildrenListingState.Listed);
        var watcher = _fileSystem.GetLiveWatcher(TestFileSystem.NativePath("a"));

        expansion.Dispose();
        await _graph.CleanUpAsync();

        Assert.True(watcher.IsDisposed);
        folderPin.Dispose();
    }

    [Fact]
    public async Task WatchWakingUp_ListsTheFolderAgain()
    {
        // Room for one watcher only, so another subscription of higher priority sends the listing's to sleep
        using var vfs = new VirtualFileSystem(_fileSystem, NullLogger<VirtualFileSystem>.Instance, watchOptions: new VFSWatchOptions(MaxWatcherCount: 1));
        var canonical = new VFSCanonicalNodeProvider(vfs, NullLogger<VFSCanonicalNodeProvider>.Instance);
        using var graph = new NodeGraph(canonical, new FacetProviderLocator([new FsFacetProvider(NullLogger<FsFacetProvider>.Instance)]), vfs, NullLogger<NodeGraph>.Instance);
        var (pin, result) = await graph.PinAndMaterializeAsync(PathOf("a"), FacetFilter.Of("fs"));
        using var _ = pin;
        var folder = (ICNode)result.Node!;
        using var expansion = graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await WaitUntilAsync(() => folder.ChildrenState == ChildrenListingState.Listed);
        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("other"));
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath("other"), out var otherPath));
        var other = vfs.Subscribe(VFSWatchRequest.ForFolder(otherPath, new VFSReason("test", "")) with { Priority = VFSWatchPriority.High }, _ => { });

        // Missed while dormant
        AddFile("a/missed.txt", "1");
        other.Dispose();
        await WaitUntilAsync(() => folder.Children.Count == 1 && folder.ChildrenState == ChildrenListingState.Listed);

        Assert.Equal("missed.txt", Assert.Single(folder.Children).Name);
    }

    [Fact]
    public async Task FsProvider_GivesNoFacetForWrongCasing()
    {
        // On Windows the VFS finds Album.txt case-insensitively, on Linux it finds nothing. Neither gives album.txt a Facet
        AddFile("a/Album.txt", "1");

        var result = await _graph.MaterializeAsync(PathOf("a/album.txt"), FacetFilter.Of("fs"));

        Assert.False(result.IsSuccess);
    }

    // Samples from design/VFS.md, "Node paths"
    [Theory]
    [InlineData("node:///", "vfs:///")]
    [InlineData("node:///C:/Music/Album/01.mp3", "vfs:///C:/Music/Album/01.mp3")]
    [InlineData("node:///home/me/notes:", "vfs:///home/me/notes:")]
    [InlineData("node://server/share/dir", "vfs://server/share/dir")]
    public void VFSNodePaths_MapCanonicalCnodes(string node, string vfs)
    {
        Assert.True(VFSNodePaths.TryToVFSPath(NodePath.Parse(node), out var vfsPath));
        Assert.Equal(vfs, vfsPath.ToString());
        Assert.Equal(NodePath.Parse(node), VFSNodePaths.ToNodePath(vfsPath));
    }

    [Theory]
    [InlineData("node:///C:/Music/Album/01.mp3:music:")]
    [InlineData("node:///C:/dir/a.zip:archive:/sub/x.txt::")]
    [InlineData("node:///:music:/MyLibrary::")]
    public void VFSNodePaths_HaveNoVFSPathBelowFacets(string node)
    {
        Assert.False(VFSNodePaths.TryToVFSPath(NodePath.Parse(node), out _));
    }

    [Fact]
    public void VFSNodePaths_MapFsFnodeThroughItsSubject()
    {
        Assert.True(VFSNodePaths.TryToVFSPath(NodePath.Parse("node:///C:/Music/Album/01.mp3:fs:").ToCnodePath(), out var vfsPath));
        Assert.Equal("vfs:///C:/Music/Album/01.mp3", vfsPath.ToString());
    }

    public void Dispose()
    {
        _graph.Dispose();
        _vfs.Dispose();
    }

    /// <summary>
    /// Pins and materializes the folder for the whole test, and expands it.
    /// </summary>
    private async Task<ICNode> ExpandAsync(string relativePath, ExpansionQuery expansion)
    {
        var (_, result) = await _graph.PinAndMaterializeAsync(PathOf(relativePath), FacetFilter.Of("fs"));
        var folder = Assert.IsAssignableFrom<ICNode>(result.Node);
        _graph.Pin(folder.Path, expansion: expansion);
        await WaitUntilAsync(() => folder.ChildrenState == ChildrenListingState.Listed);
        return folder;
    }

    private async Task RaiseAndWaitAsync(Action<TestFileSystemWatcher> raise)
    {
        var appliedBefore = Volatile.Read(ref _appliedCount);
        raise(_fileSystem.GetLiveWatcher(TestFileSystem.NativePath("a")));
        await WaitUntilAsync(() => Volatile.Read(ref _appliedCount) > appliedBefore);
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

    private void AddFile(string relativePath, string content) => _fileSystem.Mock.AddFile(TestFileSystem.NativePath(relativePath), new MockFileData(content));

    private static NodePath PathOf(string relativePath)
    {
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath(relativePath), out var vfsPath));
        return VFSNodePaths.ToNodePath(vfsPath);
    }

    private readonly TestFileSystem _fileSystem = new();
    private readonly VirtualFileSystem _vfs;
    private readonly NodeGraph _graph;
    private int _appliedCount;
}
