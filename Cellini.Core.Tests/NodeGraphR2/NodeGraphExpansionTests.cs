using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.NodeGraphR2;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.NodeGraphR2;

// Samples from design/NodeGraph.md, "Discovery" and "Expansion"
public sealed class NodeGraphExpansionTests : IDisposable
{
    [Fact]
    public async Task CnodeExpansion_ListsCanonicalChildrenWithImmediateFs()
    {
        var canonical = new FakeCanonicalProvider("folder/a.zip", "folder/album/");
        var fs = FakeFacetProvider.ForPaths("fs", "folder");
        using var graph = CreateGraph(canonical, fs);
        var folder = await PinAndMaterializeFolderAsync(graph, "folder");
        var states = new List<ChildrenListingState>();
        folder.Changed += (_, e) => states.Add(folder.ChildrenState);

        using var pin = graph.Pin(folder.Path, FacetFilter.Of("fs"), new ExpansionQuery(FacetFilter.Of("fs")));
        await WaitUntilAsync(() => folder.ChildrenState == ChildrenListingState.Listed);

        Assert.Equal(["a.zip", "album"], folder.Children.Select(child => child.Name).Order().ToArray());
        Assert.All(folder.Children, child => Assert.NotNull(child.GetFNode("fs")));
        // The fs provider is skipped for children of the cnode provider, as fs came along. It was only asked for the pinned folder itself
        Assert.Equal([Path("folder")], fs.Attempts);
        Assert.Contains(ChildrenListingState.Listed, states);
    }

    [Fact]
    public async Task CnodeExpansion_AppliesRestrictions()
    {
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/a.zip", "folder/album/"));
        var folder = await PinAndMaterializeFolderAsync(graph, "folder");

        using var pin = graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs"), FakeCanonicalProvider.FoldersOnly));
        await WaitUntilAsync(() => folder.ChildrenState == ChildrenListingState.Listed);

        Assert.Equal("album", Assert.Single(folder.Children).Name);
    }

    [Fact]
    public async Task CnodeExpansion_AttemptsOtherFacetsOnChildren()
    {
        var music = FakeFacetProvider.ForPaths("music", "folder/album/01.mp3");
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/01.mp3", "folder/album/cover.jpg"), music);
        var album = await PinAndMaterializeFolderAsync(graph, "folder/album");

        using var pin = graph.Pin(album.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs", "music")));
        await WaitUntilAsync(() => album.ChildrenState == ChildrenListingState.Listed);

        var track = album.Children.Single(child => child.Name == "01.mp3");
        Assert.NotNull(track.GetFNode("fs"));
        Assert.NotNull(track.GetFNode("music"));
        Assert.Null(album.Children.Single(child => child.Name == "cover.jpg").GetFNode("music"));
    }

    [Fact]
    public async Task CnodeExpansion_DoesNotCreateChildrenWithoutFacet()
    {
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/01.mp3", "folder/album/other/"), FakeFacetProvider.ForPaths("music", "folder/album/01.mp3"));
        var album = await PinAndMaterializeFolderAsync(graph, "folder/album");

        using var pin = graph.Pin(album.Path, expansion: new ExpansionQuery(FacetFilter.Of("music")));
        await WaitUntilAsync(() => album.ChildrenState == ChildrenListingState.Listed);

        Assert.Equal("01.mp3", Assert.Single(album.Children).Name);
        Assert.Null(graph.TryGetNode(Path("folder/album/other")));
    }

    [Fact]
    public async Task FNodeExpansion_ListsPrivateChildrenWithImmediateOwnFacet()
    {
        var music = FakeFacetProvider.ForPaths("music", "folder/album");
        music.PrivateChildren[Path("folder/album:music:")] = ["track1", "track2"];
        var lyrics = FakeFacetProvider.ForPaths("lyrics", "folder/album:music:/track1::");
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/"), music, lyrics);
        var (albumPin, result) = await graph.PinAndMaterializeAsync(Path("folder/album:music:"));
        var album = (IFNode)result.Node!;

        using var pin = graph.Pin(album.Path, expansion: new ExpansionQuery(FacetFilter.Of("lyrics")));
        await WaitUntilAsync(() => album.ChildrenState == ChildrenListingState.Listed);

        Assert.Equal([Path("folder/album:music:/track1::"), Path("folder/album:music:/track2::")], album.Children.Select(child => child.Path).Order(Comparer<NodePath>.Create((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()))).ToArray());
        Assert.All(album.Children, child => Assert.NotNull(child.GetFNode("music")));
        Assert.NotNull(graph.TryGetNode(Path("folder/album:music:/track1:lyrics:")));
        Assert.Null(graph.TryGetNode(Path("folder/album:music:/track2:lyrics:")));
        // music came along with the private listing, so its provider is only asked for the album itself
        Assert.Equal([Path("folder/album")], music.Attempts);
        albumPin.Dispose();
    }

    [Fact]
    public async Task CnodeExpansion_NeverListsPrivateChildrenOfFnodes()
    {
        var music = FakeFacetProvider.ForPaths("music", "folder/album");
        music.PrivateChildren[Path("folder/album:music:")] = ["track1"];
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/01.mp3"), music);
        var (albumPin, result) = await graph.PinAndMaterializeAsync(Path("folder/album"), FacetFilter.Of("fs", "music"));
        var album = (ICNode)result.Node!;

        using var pin = graph.Pin(album.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await WaitUntilAsync(() => album.ChildrenState == ChildrenListingState.Listed);

        Assert.Equal("01.mp3", Assert.Single(album.Children).Name);
        Assert.Empty(music.PrivateListings);
        albumPin.Dispose();
    }

    [Fact]
    public async Task MergedQueries_ListWithSupersetOfFiltersAndSharedRestrictions()
    {
        var canonical = new FakeCanonicalProvider("folder/album/", "folder/01.mp3");
        using var graph = CreateGraph(canonical, FakeFacetProvider.ForPaths("music", "folder/01.mp3"));
        var folder = await PinAndMaterializeFolderAsync(graph, "folder");
        using var navTree = graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs"), FakeCanonicalProvider.FoldersOnly));
        await WaitUntilAsync(() => folder.ChildrenState == ChildrenListingState.Listed);
        Assert.Equal("album", Assert.Single(folder.Children).Name);
        var states = new List<ChildrenListingState>();
        folder.Changed += (_, _) => states.Add(folder.ChildrenState);

        using var musicBrowser = graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("music")));
        await WaitUntilAsync(() => folder.Children.Count == 2);

        Assert.Equal(ChildrenListingState.Relisting, states[0]);
        Assert.NotNull(folder.Children.Single(child => child.Name == "01.mp3").GetFNode("music"));
        Assert.Equal(2, canonical.Listings.Count);
    }

    [Fact]
    public async Task ExpansionOnUnknownPath_StartsOnceNodeExists()
    {
        var canonical = new FakeCanonicalProvider("folder/a.txt");
        using var graph = CreateGraph(canonical, FakeFacetProvider.ForPaths("fs", "folder"));

        using var pin = graph.Pin(Path("folder"), expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await graph.CleanUpAsync();
        Assert.Empty(canonical.Listings);
        await graph.MaterializeAsync(Path("folder"), FacetFilter.Of("fs"));
        await WaitUntilAsync(() => graph.TryGetNode(Path("folder/a.txt")) is not null);

        Assert.Equal([Path("folder")], canonical.Listings);
    }

    [Fact]
    public async Task RemovingExpansion_DiscardsChildrenAndResetsState()
    {
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/a.txt"));
        var folder = await PinAndMaterializeFolderAsync(graph, "folder");
        var expansionPin = graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await WaitUntilAsync(() => folder.ChildrenState == ChildrenListingState.Listed);
        var child = Assert.Single(folder.Children);

        expansionPin.Dispose();
        await graph.CleanUpAsync();

        Assert.True(child.IsDetached);
        Assert.Empty(folder.Children);
        Assert.Equal(ChildrenListingState.NotListed, folder.ChildrenState);
    }

    [Fact]
    public async Task RemovingExpansion_CancelsListingInProgress()
    {
        var canonical = new FakeCanonicalProvider("folder/a.txt") { Gate = new TaskCompletionSource() };
        using var graph = CreateGraph(canonical);
        var folder = await PinAndMaterializeFolderAsync(graph, "folder");

        var expansionPin = graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await WaitUntilAsync(() => canonical.Listings.Count == 1);
        expansionPin.Dispose();
        await WaitUntilAsync(() => canonical.CancelledCount == 1);
        await graph.CleanUpAsync();

        Assert.Empty(folder.Children);
        Assert.Equal(ChildrenListingState.NotListed, folder.ChildrenState);
    }

    [Fact]
    public async Task FailedListing_SetsErrorAndIsNotRepeatedByItself()
    {
        var canonical = new FakeCanonicalProvider("folder/a.txt");
        canonical.FailingPaths.Add(Path("folder"));
        using var graph = CreateGraph(canonical);
        var folder = await PinAndMaterializeFolderAsync(graph, "folder");

        using var pin = graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await WaitUntilAsync(() => folder.ChildrenState == ChildrenListingState.Failed);
        using var samePin = graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await graph.CleanUpAsync();

        Assert.Equal(NodeErrorKind.AccessDenied, folder.ChildrenError?.Kind);
        Assert.Single(canonical.Listings);
    }

    [Fact]
    public async Task Relisting_DropsChildrenNoLongerListed()
    {
        var canonical = new FakeCanonicalProvider("folder/a.txt", "folder/b.txt");
        using var graph = CreateGraph(canonical, FakeFacetProvider.ForPaths("music"));
        var folder = await PinAndMaterializeFolderAsync(graph, "folder");
        using var pin = graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await WaitUntilAsync(() => folder.Children.Count == 2);
        var removed = folder.Children.Single(child => child.Name == "b.txt");

        canonical.Remove("folder/b.txt");
        using var widerPin = graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("music")));
        await WaitUntilAsync(() => canonical.Listings.Count == 2 && folder.ChildrenState == ChildrenListingState.Listed);

        Assert.Equal("a.txt", Assert.Single(folder.Children).Name);
        Assert.True(removed.IsDetached);
    }

    public void Dispose() => _vfs.Dispose();

    private static async Task<ICNode> PinAndMaterializeFolderAsync(NodeGraph graph, string path)
    {
        // Pinned for the whole test, so the folder stays while expansions come and go
        var (_, result) = await graph.PinAndMaterializeAsync(Path(path), FacetFilter.Of("fs"));
        return Assert.IsAssignableFrom<ICNode>(result.Node);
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

    private NodeGraph CreateGraph(FakeCanonicalProvider canonical, params IFacetProvider[] providers)
    {
        // Folders that tests pin and materialize get their fs fnode from a facet provider, as the canonical one only gives fs to the children it lists
        var withFs = providers.Any(provider => provider.Facets.Contains("fs"))
            ? providers
            : [.. providers, new FakeFacetProvider("fs", path => MaterializationAttemptResult.Success(new FakeFsData(path.Name, isFolder: true)))];
        return new NodeGraph(canonical, new FacetProviderLocator(withFs), _vfs, NullLogger<NodeGraph>.Instance);
    }

    private static NodePath Path(string path) => NodePath.Parse("node:///" + path);

    private readonly VirtualFileSystem _vfs = new(new MockFileSystem(), NullLogger<VirtualFileSystem>.Instance);
}
