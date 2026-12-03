using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.Graph;

// Samples from design/NodeGraph.md, "Materializing" and "Materialization errors"
public sealed class NodeGraphMaterializeTests : IDisposable
{
    [Fact]
    public async Task MaterializeFNode_CreatesSubjectAndVirtualParents()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("archive", "folder/a.zip"));

        var result = await graph.MaterializeAsync(Path("folder/a.zip:archive:"));

        var fnode = Assert.IsAssignableFrom<IFNode>(result.Node);
        Assert.Equal("archive", fnode.Facet);
        Assert.Equal(Path("folder/a.zip"), fnode.Subject.Path);
        var folder = Assert.IsAssignableFrom<ICNode>(graph.TryGetNode(Path("folder")));
        Assert.True(folder.IsVirtual);
        Assert.Same(graph.Root, folder.Parent);
        Assert.Same(fnode.Subject, Assert.Single(folder.Children));
        Assert.Same(fnode, graph.TryGetNode(Path("folder/a.zip:archive:")));
    }

    [Fact]
    public async Task MaterializeCNode_CreatesChainOnlyOnSuccess()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("music", "folder/album/01.mp3"));

        var failure = await graph.MaterializeAsync(Path("folder/album/cover.jpg"), FacetFilter.Of("music"));
        Assert.False(failure.IsSuccess);
        Assert.Equal(NodeErrorKind.NotFound, failure.Error.Kind);
        Assert.Null(graph.TryGetNode(Path("folder")));

        var success = await graph.MaterializeAsync(Path("folder/album/01.mp3"), FacetFilter.Of("music"));
        var track = Assert.IsAssignableFrom<ICNode>(success.Node);
        Assert.NotNull(track.GetFNode("music"));
        Assert.True(((ICNode)graph.TryGetNode(Path("folder/album"))!).IsVirtual);
    }

    [Fact]
    public async Task MaterializeInPrivateTree_MaterializesEveryFNodeOnTheWay()
    {
        var archive = FakeFacetProvider.ForPaths("archive", "a.zip", "a.zip:archive:/sub::");
        var text = FakeFacetProvider.ForPaths("text", "a.zip:archive:/sub/x.txt::");
        using var graph = CreateGraph(archive, text);

        var result = await graph.MaterializeAsync(Path("a.zip:archive:/sub/x.txt:text:"));

        Assert.True(result.IsSuccess);
        Assert.Equal([Path("a.zip"), Path("a.zip:archive:/sub::")], archive.Attempts);
        var sub = Assert.IsAssignableFrom<ICNode>(graph.TryGetNode(Path("a.zip:archive:/sub::")));
        Assert.Same(graph.TryGetNode(Path("a.zip:archive:")), sub.Parent);
        var subArchive = Assert.IsAssignableFrom<IFNode>(graph.TryGetNode(Path("a.zip:archive:/sub")));
        Assert.Equal(Path("a.zip:archive:/sub/x.txt::"), Assert.Single(subArchive.Children).Path);
    }

    [Fact]
    public async Task MaterializeInPrivateTree_KeepsFNodesOnTheWayWhenTargetFails()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("archive", "a.zip", "a.zip:archive:/sub::"), FakeFacetProvider.ForPaths("text"));

        var result = await graph.MaterializeAsync(Path("a.zip:archive:/sub/x.txt:text:"));

        Assert.False(result.IsSuccess);
        Assert.NotNull(graph.TryGetNode(Path("a.zip:archive:/sub")));
        Assert.Null(graph.TryGetNode(Path("a.zip:archive:/sub/x.txt::")));
    }

    [Fact]
    public async Task MaterializeFNodeOfRoot_AttachesToRoot()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("music", ""));

        var result = await graph.MaterializeAsync(NodePath.Parse("node:///:music:"));

        Assert.Same(graph.Root, Assert.IsAssignableFrom<IFNode>(result.Node).Subject);
        Assert.False(graph.Root.IsVirtual);
    }

    [Fact]
    public async Task Materialize_KeepsExistingFNodes()
    {
        var music = FakeFacetProvider.ForPaths("music", "01.mp3");
        using var graph = CreateGraph(music);

        var first = await graph.MaterializeAsync(Path("01.mp3:music:"));
        var second = await graph.MaterializeAsync(Path("01.mp3:music:"));
        await graph.MaterializeAsync(Path("01.mp3"), FacetFilter.Of("music"));

        Assert.Same(first.Node, second.Node);
        Assert.Single(music.Attempts);
    }

    [Fact]
    public async Task Materialize_FNodeCarriesErrorOfProvider()
    {
        var error = new NodeError(NodeErrorKind.Failed, "Tags cannot be read");
        using var graph = CreateGraph(new FakeFacetProvider("music", _ => MaterializationAttemptResult.Success(new FakeFacetData("broken"), error)));

        var result = await graph.MaterializeAsync(Path("folder/broken.mp3"), FacetFilter.Of("music"));

        var cnode = Assert.IsAssignableFrom<ICNode>(result.Node);
        Assert.Same(error, cnode.GetFNode("music")!.Error);
        Assert.False(cnode.IsVirtual);
    }

    [Fact]
    public async Task Materialize_ReturnsFailureOfProviderWithoutCreatingNodes()
    {
        var error = new NodeError(NodeErrorKind.AccessDenied, "Denied");
        using var graph = CreateGraph(new FakeFacetProvider("music", _ => MaterializationAttemptResult.Failure(error)));

        var result = await graph.MaterializeAsync(Path("folder/broken.mp3"), FacetFilter.Of("music"));

        Assert.Same(error, result.Error);
        Assert.Null(graph.TryGetNode(Path("folder")));
    }

    [Fact]
    public async Task Materialize_TurnsExceptionsOfProviderIntoFailures()
    {
        using var graph = CreateGraph(new FakeFacetProvider("music", _ => throw new UnauthorizedAccessException("Denied")));

        var result = await graph.MaterializeAsync(Path("a.mp3"), FacetFilter.Of("music"));

        Assert.Equal(NodeErrorKind.AccessDenied, result.Error?.Kind);
    }

    [Fact]
    public async Task Materialize_RaisesNodeEventsAfterUpdate()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("music", "folder/01.mp3"));
        var rootChanges = new List<NodeChangeKinds>();
        graph.Root.Changed += (_, e) => rootChanges.Add(e.Kinds);

        var result = await graph.MaterializeAsync(Path("folder/01.mp3"), FacetFilter.Of("music"));

        Assert.Equal([NodeChangeKinds.Children], rootChanges);
        Assert.NotNull(result.Node);
    }

    [Fact]
    public async Task Materialize_SameFNodeConcurrently_CreatesOneAndDisposesOtherData()
    {
        var datas = new List<FakeFacetData>();
        using var graph = CreateGraph(new FakeFacetProvider("music", _ =>
        {
            var data = new FakeFacetData("track");
            lock (datas)
                datas.Add(data);
            return MaterializationAttemptResult.Success(data);
        }));

        var results = await Task.WhenAll(
            Task.Run(() => graph.MaterializeAsync(Path("01.mp3:music:"))),
            Task.Run(() => graph.MaterializeAsync(Path("01.mp3:music:"))));

        Assert.Same(results[0].Node, results[1].Node);
        Assert.Equal(datas.Count - 1, datas.Count(data => data.IsDisposed));
    }

    [Fact]
    public async Task Materialize_RejectsOtherSchemes()
    {
        using var graph = CreateGraph();

        await Assert.ThrowsAsync<ArgumentException>(() => graph.MaterializeAsync(NodePath.Parse("music:///folder")));
    }

    [Fact]
    public async Task CanMaterialize_ProbesWithoutCreating()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("music", "folder/01.mp3"));

        Assert.True(await graph.CanMaterializeAsync(Path("folder/01.mp3"), FacetFilter.Of("music")));
        Assert.True(await graph.CanMaterializeAsync(Path("folder/01.mp3:music:")));
        Assert.False(await graph.CanMaterializeAsync(Path("folder/cover.jpg")));
        Assert.Null(graph.TryGetNode(Path("folder")));
    }

    [Fact]
    public async Task CanMaterialize_NeedsKnownFNodesOnTheWay()
    {
        using var graph = CreateGraph(FakeFacetProvider.ForPaths("archive", "a.zip", "a.zip:archive:/x.txt::"));

        Assert.False(await graph.CanMaterializeAsync(Path("a.zip:archive:/x.txt")));
        await graph.MaterializeAsync(Path("a.zip:archive:"));
        Assert.True(await graph.CanMaterializeAsync(Path("a.zip:archive:/x.txt")));
    }

    [Fact]
    public async Task Dispose_DisposesFacetDataAndDetachesNodes()
    {
        var graph = CreateGraph(FakeFacetProvider.ForPaths("music", "01.mp3"));
        var fnode = (IFNode)(await graph.MaterializeAsync(Path("01.mp3:music:"))).Node!;

        graph.Dispose();

        Assert.True(((FakeFacetData)fnode.Data).IsDisposed);
        Assert.True(fnode.IsDetached);
        Assert.True(fnode.Subject.IsDetached);
    }

    [Fact]
    public void Locator_RejectsTwoProvidersOfOneFacet()
    {
        var exception = Assert.Throws<ArgumentException>(() => new FacetProviderLocator([FakeFacetProvider.ForPaths("music"), FakeFacetProvider.ForPaths("music")]));

        Assert.Contains("music", exception.Message);
    }

    [Fact]
    public void Locator_CollectsPrivateTreeFacets()
    {
        var locator = new FacetProviderLocator([FakeFacetProvider.ForPaths("music"), FakeFacetProvider.ForPaths("archive"), new FsFacetProvider(NullLogger<FsFacetProvider>.Instance)]);

        Assert.Equal(["archive", "music"], locator.PrivateTreeFacets);
        Assert.Equal(FacetIconAssets.GetRef("fs"), locator.GetFacetIcon("fs"));
        // Providers declare no icons by default
        Assert.Null(locator.GetFacetIcon("music"));
    }

    [Fact]
    public void Locator_RejectsPrivateTreeOfAFacetTheProviderDoesNotProvide()
    {
        var exception = Assert.Throws<ArgumentException>(() => new FacetProviderLocator([new ForeignTreeProvider()]));

        Assert.Contains("lyrics", exception.Message);
    }

    [Fact]
    public void FacetFilter_MergesAndComparesByValue()
    {
        Assert.Equal(FacetFilter.Of("fs", "music"), FacetFilter.Of("fs").Union(FacetFilter.Of("music")));
        Assert.Equal(FacetFilter.Any, FacetFilter.Of("fs").Union(FacetFilter.Any));
        Assert.Equal(FacetFilter.None, FacetFilter.Of());
        Assert.True(FacetFilter.Any.Contains("music"));
        Assert.False(FacetFilter.None.Contains("music"));
        Assert.Throws<ArgumentException>(() => FacetFilter.Of("node"));
    }

    public void Dispose() => _vfs.Dispose();

    private NodeGraph CreateGraph(params IFacetProvider[] providers)
    {
        // Without cleanup, so materialized nodes can be checked without pinning them. Cleanup is covered by NodeGraphPinTests
        return new NodeGraph(new FakeCanonicalProvider(), new FacetProviderLocator(providers), _vfs, NullLogger<NodeGraph>.Instance, new NodeGraphOptions(IsCleanupEnabled: false));
    }

    private static NodePath Path(string path) => NodePath.Parse("node:///" + path);

    private readonly VirtualFileSystem _vfs = new(new MockFileSystem(), NullLogger<VirtualFileSystem>.Instance);

    /// <summary>
    /// Provides music, but declares a private tree for lyrics
    /// </summary>
    private sealed class ForeignTreeProvider : IFacetProvider
    {
        public IReadOnlyCollection<string> Facets { get; } = ["music"];

        public IReadOnlyCollection<string> PrivateTreeFacets { get; } = ["lyrics"];

        public ValueTask<bool> ProbeAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken) => ValueTask.FromResult(false);

        public ValueTask<MaterializationAttemptResult> AttemptMaterializationAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken)
            => ValueTask.FromResult(MaterializationAttemptResult.None);

        public ValueTask<CNodeList> ListPrivateAsync(IFNode fnode, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken) => ValueTask.FromResult(CNodeList.Empty);
    }
}
