using System.IO.Abstractions.TestingHelpers;
using System.IO.Compression;
using Cellini.Core.Actions;
using Cellini.Core.Assets;
using Cellini.Core.Desktop;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.Tests.VFS;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Lapidary.Archive.Tests;

// Browsing into archives with the actions of Core, as the file browser does, on a mock file system
public sealed class ArchiveBrowsingTests : IDisposable
{
    public ArchiveBrowsingTests()
    {
        AddZip("folder/a.zip", ("sub/x.txt", "12345"), ("readme.md", "hi"));
        _fileSystem.Mock.AddFile(TestFileSystem.NativePath("folder/b.txt"), new MockFileData("text"));
        _vfs = new VirtualFileSystem(_fileSystem, NullLogger<VirtualFileSystem>.Instance);
        var canonical = new VFSCanonicalNodeProvider(_vfs, NullLogger<VFSCanonicalNodeProvider>.Instance);
        var fs = new FsFacetProvider(NullLogger<FsFacetProvider>.Instance);
        var archive = new ArchiveFacetProvider(_vfs, NullLogger<ArchiveFacetProvider>.Instance);
        _graph = new NodeGraph(canonical, new FacetProviderLocator([fs, archive]), _vfs, NullLogger<NodeGraph>.Instance);
        _browser = new FacetBrowser(_graph, NullLogger<FacetBrowser>.Instance, FacetFilter.Of(FsFacetData.Facet));
        _context = new NodeActionContext(_browser, null);
    }

    [Fact]
    public void Graph_DeclaresArchiveAsPrivateTree()
    {
        Assert.Equal([ArchiveEntryData.Facet], _graph.PrivateTreeFacets);
        Assert.Equal(AssetRef.FromAlias("archive/icon"), _graph.GetFacetIcon(ArchiveEntryData.Facet));
        Assert.Equal(AssetRef.FromAlias("fs/icon"), _graph.GetFacetIcon(FsFacetData.Facet));
        Assert.Null(_graph.GetFacetIcon("music"));
    }

    [Fact]
    public async Task ZipFile_IsBrowsedAsArchive()
    {
        await _browser.NavigateAsync(PathOf("folder"));
        var zip = await PinAsync("folder/a.zip");

        var browseAs = Assert.Single(await _browsing.GetActionsAsync([zip], _context, CancellationToken.None));
        await browseAs.ExecuteAsync();

        Assert.Equal(NodeActionIds.BrowseAs(ArchiveEntryData.Facet), browseAs.Id);
        Assert.Equal("Browse as archive", browseAs.Label);
        Assert.Equal(FacetIconAssets.GetRef(ArchiveEntryData.Facet), browseAs.Icon);
        Assert.True(browseAs.IsDefault);
        Assert.Equal(PathOf("folder/a.zip:archive:"), _browser.LocationPath);
        Assert.IsAssignableFrom<IFNode>(_browser.LocationNode);
    }

    [Fact]
    public async Task TextFile_IsNotBrowsed()
    {
        await _browser.NavigateAsync(PathOf("folder"));
        var text = await PinAsync("folder/b.txt");

        Assert.Empty(await _browsing.GetActionsAsync([text], _context, CancellationToken.None));
    }

    [Fact]
    public async Task FolderInArchive_IsEnteredAsItsFnode()
    {
        await _browser.NavigateAsync(PathOf("folder/a.zip:archive:"));
        var root = Assert.IsAssignableFrom<IFNode>(_browser.LocationNode);
        using var expansion = _graph.Pin(root.Path, expansion: new ExpansionQuery(FacetFilter.Of(ArchiveEntryData.Facet)));
        await WaitUntilAsync(() => root.ChildrenState == ChildrenListingState.Listed);
        var sub = root.Children.Single(child => child.Name == "sub");

        var enter = Assert.Single(await _browsing.GetActionsAsync([sub], _context, CancellationToken.None));
        await enter.ExecuteAsync();

        Assert.Equal(NodeActionIds.Enter, enter.Id);
        Assert.Equal(PathOf("folder/a.zip:archive:/sub"), _browser.LocationPath);
        Assert.IsAssignableFrom<IFNode>(_browser.LocationNode);
    }

    [Fact]
    public async Task EntryNodes_ReadArchiveEntriesLikeFiles()
    {
        await _browser.NavigateAsync(PathOf("folder/a.zip:archive:"));
        var root = (IFNode)_browser.LocationNode!;
        using var expansion = _graph.Pin(root.Path, expansion: new ExpansionQuery(FacetFilter.Of(ArchiveEntryData.Facet)));
        await WaitUntilAsync(() => root.ChildrenState == ChildrenListingState.Listed);
        var sub = root.Children.Single(child => child.Name == "sub");
        var readme = root.Children.Single(child => child.Name == "readme.md");

        Assert.True(EntryNodes.IsContainer(root));
        Assert.Equal("Compressed Folder", EntryNodes.GetEntryData(root)?.TypeDescription);
        Assert.True(EntryNodes.IsContainer(sub));
        Assert.Equal(EntryTypeDescriptions.Folder, EntryNodes.GetEntryData(sub)?.TypeDescription);
        Assert.False(EntryNodes.IsContainer(readme));
        Assert.Equal("MD File", EntryNodes.GetEntryData(readme)?.TypeDescription);
        Assert.Equal(2, EntryNodes.GetEntryData(readme)?.Size);
        Assert.Equal(PathOf("folder/a.zip:archive:/sub"), EntryNodes.GetEnterPath(sub));
    }

    [Fact]
    public async Task Resolver_MakesBrowsingTheOnlyDefaultOfAZipFile()
    {
        await _browser.NavigateAsync(PathOf("folder"));
        var zip = await PinAsync("folder/a.zip");
        var resolver = new NodeActionResolver([_browsing, new DesktopShellNodeActionProvider(new ApplicationShell())], NullLogger<NodeActionResolver>.Instance);

        var actions = await resolver.GetActionsAsync([zip], _context);

        Assert.Equal([NodeActionIds.BrowseAs(ArchiveEntryData.Facet), NodeActionIds.OpenWithDefaultApplication, NodeActionIds.Reveal], actions.Select(action => action.Id));
        Assert.Equal([true, false, false], actions.Select(action => action.IsDefault));
    }

    public void Dispose()
    {
        foreach (var pin in _pins)
            pin.Dispose();
        _browser.Dispose();
        _graph.Dispose();
        _vfs.Dispose();
    }

    private async Task<ICNode> PinAsync(string relativePath)
    {
        var (pin, result) = await _graph.PinAndMaterializeAsync(PathOf(relativePath), FacetFilter.Of(FsFacetData.Facet));
        _pins.Add(pin);
        return Assert.IsAssignableFrom<ICNode>(result.Node);
    }

    /// <summary>
    /// Writes a zip file into the mock file system
    /// </summary>
    private void AddZip(string relativePath, params (string Name, string Content)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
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

    /// <summary>
    /// Opens every file with one application and does nothing
    /// </summary>
    private sealed class ApplicationShell : IDesktopShell
    {
        public string RevealLabel => "Reveal";

        public ValueTask<DesktopApplication?> GetDefaultApplicationAsync(string nativePath, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<DesktopApplication?>(new DesktopApplication("Unpacker", null));

        public Task OpenWithDefaultApplicationsAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RevealAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private readonly TestFileSystem _fileSystem = new();
    private readonly VirtualFileSystem _vfs;
    private readonly NodeGraph _graph;
    private readonly FacetBrowser _browser;
    private readonly NodeActionContext _context;
    private readonly BrowsingNodeActionProvider _browsing = new(NullLogger<BrowsingNodeActionProvider>.Instance);
    private readonly List<PinHandle> _pins = [];
}
