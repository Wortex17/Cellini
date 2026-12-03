using System.IO.Abstractions.TestingHelpers;
using System.IO.Compression;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.Tests.VFS;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Lapidary.Archive.Tests;

// The archive provider in a graph with the VFS backed providers, on a mock file system with watchers fired by hand
public sealed class ArchiveFacetProviderTests : IDisposable
{
    public ArchiveFacetProviderTests()
    {
        _vfs = new VirtualFileSystem(_fileSystem, NullLogger<VirtualFileSystem>.Instance);
        var canonical = new VFSCanonicalNodeProvider(_vfs, NullLogger<VFSCanonicalNodeProvider>.Instance);
        var fs = new FsFacetProvider(NullLogger<FsFacetProvider>.Instance);
        var archive = new ArchiveFacetProvider(_vfs, NullLogger<ArchiveFacetProvider>.Instance);
        _graph = new NodeGraph(canonical, new FacetProviderLocator([fs, archive]), _vfs, NullLogger<NodeGraph>.Instance);
    }

    [Fact]
    public async Task Materialize_EntryInArchive_BuildsPrivateTree()
    {
        AddZip("folder/a.zip", ("sub/x.txt", "12345"), ("readme.md", "hi"));

        var (pin, result) = await _graph.PinAndMaterializeAsync(PathOf("folder/a.zip:archive:/sub/x.txt"));

        var entry = Assert.IsAssignableFrom<IFNode>(result.Node);
        var data = Assert.IsType<ArchiveEntryData>(entry.Data);
        Assert.Equal("sub/x.txt", data.EntryPath);
        Assert.Equal(5, data.Size);
        Assert.False(data.IsDirectory);
        // The directory sub has no entry of its own, it is derived from the path of x.txt
        var sub = Assert.IsAssignableFrom<IFNode>(_graph.TryGetNode(PathOf("folder/a.zip:archive:/sub")));
        Assert.True(((ArchiveEntryData)sub.Data).IsDirectory);
        Assert.True(((ArchiveEntryData)((IFNode)_graph.TryGetNode(PathOf("folder/a.zip:archive:"))!).Data).IsArchiveRoot);
        Assert.Equal([PathOf("folder/a.zip")], _graph.GetSources(entry));
        pin.Dispose();
    }

    [Fact]
    public async Task Materialize_MissingEntry_Fails()
    {
        AddZip("folder/a.zip", ("readme.md", "hi"));

        var result = await _graph.MaterializeAsync(PathOf("folder/a.zip:archive:/missing.txt"));

        Assert.False(result.IsSuccess);
    }

    [Theory]
    [InlineData("folder/a.txt")]
    [InlineData("folder/fake.zip")]
    public async Task Materialize_NoZipFile_GetsNoArchive(string path)
    {
        AddZip("folder/a.txt", ("readme.md", "hi"));
        _fileSystem.Mock.AddFile(TestFileSystem.NativePath("folder/fake.zip"), new MockFileData("not a zip"));

        var result = await _graph.MaterializeAsync(PathOf(path + ":archive:"));

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task Expansion_ListsTopLevelEntries()
    {
        AddZip("folder/a.zip", ("sub/x.txt", "12345"), ("readme.md", "hi"), ("docs/", ""), ("docs/a.txt", "a"));

        var root = await ExpandAsync("folder/a.zip:archive:", new ExpansionQuery(FacetFilter.None));

        Assert.Equal(["docs", "readme.md", "sub"], root.Children.Select(child => child.Name).Order().ToArray());
        Assert.All(root.Children, child => Assert.NotNull(child.GetFNode(ArchiveEntryData.Facet)));
    }

    [Fact]
    public async Task Expansion_ListsEntriesOfDirectory_AndAppliesFoldersOnly()
    {
        AddZip("folder/a.zip", ("docs/a.txt", "a"), ("docs/inner/b.txt", "b"));

        var docs = await ExpandAsync("folder/a.zip:archive:/docs", new ExpansionQuery(FacetFilter.None, VFSCanonicalNodeProvider.FoldersOnly));

        Assert.Equal("inner", Assert.Single(docs.Children).Name);
    }

    [Fact]
    public async Task CanonicalExpansion_GivesArchiveOnlyToZipFiles()
    {
        AddZip("folder/a.zip", ("readme.md", "hi"));
        _fileSystem.Mock.AddFile(TestFileSystem.NativePath("folder/b.txt"), new MockFileData("text"));
        var (folderPin, folderResult) = await _graph.PinAndMaterializeAsync(PathOf("folder"), FacetFilter.Of("fs"));
        var folder = (ICNode)folderResult.Node!;

        using var expansion = _graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs", ArchiveEntryData.Facet)));
        await WaitUntilAsync(() => folder.ChildrenState == ChildrenListingState.Listed);

        Assert.NotNull(folder.Children.Single(child => child.Name == "a.zip").GetFNode(ArchiveEntryData.Facet));
        Assert.Null(folder.Children.Single(child => child.Name == "b.txt").GetFNode(ArchiveEntryData.Facet));
        folderPin.Dispose();
    }

    [Fact]
    public async Task ChangedArchive_IsListedAgain()
    {
        AddZip("folder/a.zip", ("readme.md", "hi"));
        var root = await ExpandAsync("folder/a.zip:archive:", new ExpansionQuery(FacetFilter.None));
        Assert.Single(root.Children);

        AddZip("folder/a.zip", ("readme.md", "hi"), ("added.txt", "new"));
        _fileSystem.GetLiveWatcher(TestFileSystem.NativePath("folder")).Raise(WatcherChangeTypes.Changed, "a.zip");
        await WaitUntilAsync(() => root.Children.Count == 2 && root.ChildrenState == ChildrenListingState.Listed);

        Assert.Contains(root.Children, child => child.Name == "added.txt");
    }

    [Fact]
    public async Task OtherFileOfTheFolder_DoesNotListTheArchiveAgain()
    {
        AddZip("folder/a.zip", ("readme.md", "hi"));
        var root = await ExpandAsync("folder/a.zip:archive:", new ExpansionQuery(FacetFilter.None));
        var listedChildren = root.Children;

        // The archive watches its own file only
        _fileSystem.GetLiveWatcher(TestFileSystem.NativePath("folder")).Raise(WatcherChangeTypes.Changed, "other.txt");
        await Task.Delay(100);

        Assert.Same(listedChildren[0], Assert.Single(root.Children));
        Assert.Equal(ChildrenListingState.Listed, root.ChildrenState);
    }

    public void Dispose()
    {
        _graph.Dispose();
        _vfs.Dispose();
    }

    /// <summary>
    /// Pins and materializes an fnode of the archive for the whole test, and expands it.
    /// </summary>
    private async Task<IFNode> ExpandAsync(string path, ExpansionQuery expansion)
    {
        var (_, result) = await _graph.PinAndMaterializeAsync(PathOf(path));
        var fnode = Assert.IsAssignableFrom<IFNode>(result.Node);
        _graph.Pin(fnode.Path, expansion: expansion);
        await WaitUntilAsync(() => fnode.ChildrenState == ChildrenListingState.Listed);
        return fnode;
    }

    /// <summary>
    /// Writes a zip file into the mock file system. Entries ending with <c>/</c> are directories.
    /// </summary>
    private void AddZip(string relativePath, params (string Name, string Content)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                if (name.EndsWith('/'))
                    continue;
                using var writer = new StreamWriter(entry.Open());
                writer.Write(content);
            }
        }
        _fileSystem.Mock.AddFile(TestFileSystem.NativePath(relativePath), new MockFileData(buffer.ToArray()));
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

    /// <returns>The node path of <paramref name="relativePath"/> on the mock file system, which may continue below a Facet, eg. <c>folder/a.zip:archive:/sub</c>.</returns>
    private static NodePath PathOf(string relativePath)
    {
        var facetIndex = relativePath.IndexOf(':', StringComparison.Ordinal);
        var canonicalPart = facetIndex < 0 ? relativePath : relativePath[..relativePath.LastIndexOf('/', facetIndex)];
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath(canonicalPart), out var vfsPath));
        var root = VFSNodePaths.ToNodePath(vfsPath).ToString();
        return NodePath.Parse(facetIndex < 0 ? root : root + relativePath[canonicalPart.Length..]);
    }

    private readonly TestFileSystem _fileSystem = new();
    private readonly VirtualFileSystem _vfs;
    private readonly NodeGraph _graph;
}
