using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.NodeGraphR2;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.NodeGraphR2;

// Samples from design/NodeGraph.md, "Pins", "Retention" and "Cleanup"
public sealed class NodeGraphPinTests : IDisposable
{
    [Fact]
    public async Task Materialize_WithoutPin_IsDiscardedByCleanupAfterwards()
    {
        var music = FakeFacetProvider.ForPaths("music", "folder/album/01.mp3");
        using var graph = CreateGraph(music);

        var result = await graph.MaterializeAsync(Path("folder/album/01.mp3"), FacetFilter.Of("music"));

        var track = Assert.IsAssignableFrom<ICNode>(result.Node);
        Assert.True(track.IsDetached);
        Assert.Empty(track.FNodes);
        Assert.True(((FakeFacetData)Assert.Single(music.CreatedData)).IsDisposed);
        Assert.Null(graph.TryGetNode(Path("folder")));
        Assert.Empty(graph.Root.Children);
    }

    [Fact]
    public async Task PinAndMaterialize_KeepsNodeAndChain()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("music", "folder/album/01.mp3"));

        var (pin, result) = await graph.PinAndMaterializeAsync(Path("folder/album/01.mp3"), FacetFilter.Of("music"));

        Assert.False(result.Node!.IsDetached);
        Assert.NotNull(graph.TryGetNode(Path("folder/album/01.mp3:music:")));
        Assert.NotNull(graph.TryGetNode(Path("folder")));
        pin.Dispose();
    }

    [Fact]
    public async Task Unpin_DiscardsNodeAndCascadesBeyondArea()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("music", "a/b/c.mp3"));
        var (pin, result) = await graph.PinAndMaterializeAsync(Path("a/b/c.mp3"), FacetFilter.Of("music"));
        var a = graph.TryGetNode(Path("a"))!;

        pin.Dispose();
        await graph.CleanUpAsync(); // Queued after the unpin, so it waits for it

        Assert.True(result.Node!.IsDetached);
        Assert.True(a.IsDetached);
        Assert.Empty(graph.Root.Children);
    }

    [Fact]
    public async Task PinsOnSamePath_AreMerged_AndUnpinningOneKeepsTheOther()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("music", "01.mp3"));
        var (first, result) = await graph.PinAndMaterializeAsync(Path("01.mp3"), FacetFilter.Of("music"));
        var second = graph.Pin(Path("01.mp3"), FacetFilter.Of("music"));

        first.Dispose();
        await graph.CleanUpAsync();

        Assert.False(result.Node!.IsDetached);
        second.Dispose();
        await graph.CleanUpAsync();
        Assert.True(result.Node.IsDetached);
    }

    [Fact]
    public async Task CnodePin_RetainsOnlyFNodesInItsFilter()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("fs", "folder/album"), FakeFacetProvider.ForPaths("music", "folder/album"));
        var (pin, result) = await graph.PinAndMaterializeAsync(Path("folder/album"), FacetFilter.Of("fs", "music"));

        using var fsPin = graph.Pin(Path("folder/album"), FacetFilter.Of("fs"));
        pin.Dispose();
        await graph.CleanUpAsync();

        var album = (ICNode)result.Node!;
        Assert.False(album.IsDetached);
        Assert.NotNull(album.GetFNode("fs"));
        Assert.Null(album.GetFNode("music"));
    }

    [Fact]
    public async Task CnodePin_WithFilterNone_RetainsCnodeOnly()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("fs", "folder/album"));
        var (pin, result) = await graph.PinAndMaterializeAsync(Path("folder/album"), FacetFilter.Of("fs"));

        using var nonePin = graph.Pin(Path("folder/album"), FacetFilter.None);
        pin.Dispose();
        await graph.CleanUpAsync();

        var album = (ICNode)result.Node!;
        Assert.False(album.IsDetached);
        Assert.True(album.IsVirtual);
    }

    [Fact]
    public async Task PinsOfTwoBrowsers_RetainBothFNodes()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("fs", "folder/album"), FakeFacetProvider.ForPaths("music", "folder/album"));

        var (pinA, _) = await graph.PinAndMaterializeAsync(Path("folder/album"), FacetFilter.Of("fs"));
        var (pinB, _) = await graph.PinAndMaterializeAsync(Path("folder/album:music:"));
        await graph.CleanUpAsync();

        var album = (ICNode)graph.TryGetNode(Path("folder/album"))!;
        Assert.NotNull(album.GetFNode("fs"));
        Assert.NotNull(album.GetFNode("music"));
        pinA.Dispose();
        pinB.Dispose();
    }

    [Fact]
    public async Task PinInPrivateTree_RetainsParentFNodeSubjectAndChain()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("music", "folder/album", "folder/album:music:/track1::"));

        var (pin, _) = await graph.PinAndMaterializeAsync(Path("folder/album:music:/track1::"), FacetFilter.Of("music"));
        await graph.CleanUpAsync();

        Assert.NotNull(graph.TryGetNode(Path("folder/album:music:/track1::")));
        Assert.NotNull(graph.TryGetNode(Path("folder/album:music:")));
        Assert.NotNull(graph.TryGetNode(Path("folder/album")));
        Assert.NotNull(graph.TryGetNode(Path("folder")));
        pin.Dispose();
    }

    [Fact]
    public async Task PinOnUnknownPath_CreatesNothing_AndHoldsNodeOnceItExists()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("music", "folder/01.mp3"));

        using var pin = graph.Pin(Path("folder/01.mp3"), FacetFilter.Of("music"));
        await graph.CleanUpAsync();
        Assert.Null(graph.TryGetNode(Path("folder")));

        var result = await graph.MaterializeAsync(Path("folder/01.mp3"), FacetFilter.Of("music"));
        Assert.False(result.Node!.IsDetached);
    }

    [Fact]
    public async Task FailedTarget_DiscardsFNodesCreatedOnTheWay()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("archive", "a.zip", "a.zip:archive:/sub::"), FakeFacetProvider.ForPaths("text"));

        var result = await graph.MaterializeAsync(Path("a.zip:archive:/sub/x.txt:text:"));

        Assert.False(result.IsSuccess);
        Assert.Null(graph.TryGetNode(Path("a.zip")));
        Assert.Empty(graph.Root.Children);
    }

    [Fact]
    public async Task Discard_RaisesDetachedAndParentEvents()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("music", "01.mp3"));
        var (pin, result) = await graph.PinAndMaterializeAsync(Path("01.mp3"), FacetFilter.Of("music"));
        var track = (ICNode)result.Node!;
        var trackChanges = new List<NodeChangeKinds>();
        var rootChanges = new List<NodeChangeKinds>();
        track.Changed += (_, e) => trackChanges.Add(e.Kinds);
        graph.Root.Changed += (_, e) => rootChanges.Add(e.Kinds);

        pin.Dispose();
        await graph.CleanUpAsync();

        Assert.Equal([NodeChangeKinds.FNodes | NodeChangeKinds.Detached], trackChanges);
        Assert.Equal([NodeChangeKinds.Children], rootChanges);
    }

    [Fact]
    public async Task DisabledCleanup_KeepsUnretainedNodes()
    {
        using var graph = CreateGraph(new NodeGraphOptions(IsCleanupEnabled: false), FakeFacetProvider.ForPaths("music", "01.mp3"));

        var result = await graph.MaterializeAsync(Path("01.mp3"), FacetFilter.Of("music"));
        await graph.CleanUpAsync();

        Assert.False(result.Node!.IsDetached);
    }

    [Fact]
    public async Task DisabledCleanup_StillCreatesNothingForPathsThatCannotBeRealized()
    {
        using var graph = CreateGraph(new NodeGraphOptions(IsCleanupEnabled: false), FakeFacetProvider.ForPaths("music"));

        await graph.MaterializeAsync(Path("folder/01.mp3"), FacetFilter.Of("music"));

        Assert.Null(graph.TryGetNode(Path("folder")));
    }

    public void Dispose() => _vfs.Dispose();

    private NodeGraph CreateGraph(params IFacetProvider[] providers) => CreateGraph(NodeGraphOptions.Default, providers);

    private NodeGraph CreateGraph(NodeGraphOptions options, params IFacetProvider[] providers)
    {
        return new NodeGraph(new FakeCanonicalProvider(), new FacetProviderLocator(providers), _vfs, NullLogger<NodeGraph>.Instance, options);
    }

    private static NodePath Path(string path) => NodePath.Parse("node:///" + path);

    private readonly VirtualFileSystem _vfs = new(new MockFileSystem(), NullLogger<VirtualFileSystem>.Instance);
}
