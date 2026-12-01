using System.Collections.Immutable;
using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.NodeGraphR2;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.NodeGraphR2;

// Samples from design/NodeGraph.md, "Node references"
public sealed class NodeGraphReferenceTests : IDisposable
{
    [Theory]
    [InlineData("folder/album:music:/track1", "folder/album/01.mp3")]
    [InlineData("folder/album:music:/track1:lyrics:", "folder/album/01.mp3")]
    [InlineData("folder/album:music:/track1:lyrics:/line1", "folder/album/01.mp3")]
    [InlineData("config.xml:xml:/root/item", "config.xml")]
    [InlineData("folder/album/01.mp3:music:", "folder/album/01.mp3")]
    [InlineData("folder/album:music:/track1::", "folder/album/01.mp3")]
    public async Task GetSources_WalksUpToSource(string path, string expectedSource)
    {
        using var graph = CreateSampleGraph();
        // The tracks have their music fnodes, as a private listing of the album would give them
        await graph.MaterializeAsync(Path("folder/album:music:/track1"));
        var node = (await graph.MaterializeAsync(Path(path), FacetFilter.Of("music"))).Node!;

        Assert.Equal([Path(expectedSource)], graph.GetSources(node));
    }

    [Fact]
    public async Task GetSources_GivesAllSourceReferences()
    {
        using var graph = CreateSampleGraph();
        var episode = (await graph.MaterializeAsync(Path("series:video:/ep1"))).Node!;

        Assert.Equal([Path("series/ep1/ep1_1.avi"), Path("series/ep1/ep1_2.avi")], graph.GetSources(episode));
    }

    [Fact]
    public async Task FindReferencing_UsesIndexByTarget()
    {
        using var graph = CreateSampleGraph();
        var episode = (await graph.MaterializeAsync(Path("series:video:/ep1"))).Node!;

        Assert.Same(episode, Assert.Single(await graph.FindReferencingAsync(Path("series/ep1/ep1_1.avi"))));
        Assert.Empty(await graph.FindReferencingAsync(Path("series/ep1/other.avi")));
    }

    [Fact]
    public async Task ActiveReference_RetainsTargetCnodeWithoutFNodes()
    {
        using var graph = CreateGraph(isActive: true);
        var (pin, _) = await graph.PinAndMaterializeAsync(Path(":music:/t1"));

        var target = (ICNode)(await graph.MaterializeAsync(Path("folder/album/01.mp3"), FacetFilter.Of("fs"))).Node!;

        Assert.False(target.IsDetached);
        Assert.True(target.IsVirtual);
        Assert.NotNull(graph.TryGetNode(Path("folder/album")));

        pin.Dispose();
        await graph.CleanUpAsync();
        Assert.True(target.IsDetached);
    }

    [Fact]
    public async Task PassiveReference_DoesNotRetainTarget()
    {
        using var graph = CreateGraph(isActive: false);
        var (pin, _) = await graph.PinAndMaterializeAsync(Path(":music:/t1"));

        var target = (await graph.MaterializeAsync(Path("folder/album/01.mp3"), FacetFilter.Of("fs"))).Node!;

        Assert.True(target.IsDetached);
        pin.Dispose();
    }

    [Fact]
    public async Task RenamedTarget_RenamesReferences_AndStaysRetainedByThem()
    {
        using var graph = CreateGraph(isActive: true);
        var (pin, result) = await graph.PinAndMaterializeAsync(Path(":music:/t1"));
        var holder = (IFNode)result.Node!;
        var target = (await graph.MaterializeAsync(Path("folder/album/01.mp3"), FacetFilter.Of("fs"))).Node!;
        var holderChanges = new List<NodeChangeKinds>();
        holder.Changed += (_, e) => holderChanges.Add(e.Kinds);

        await graph.ApplyChangesetAsync(new NodeChangeset { Renamed = [new(Path("folder/album"), Path("folder/album2"))] });

        Assert.Equal(Path("folder/album2/01.mp3"), Assert.Single(holder.References).Target);
        Assert.Contains(holderChanges, kinds => kinds.HasFlag(NodeChangeKinds.References));
        Assert.False(target.IsDetached);
        Assert.Same(target, graph.TryGetNode(Path("folder/album2/01.mp3")));
        Assert.Same(holder, Assert.Single(await graph.FindReferencingAsync(Path("folder/album2/01.mp3"))));
        Assert.Empty(await graph.FindReferencingAsync(Path("folder/album/01.mp3")));
        pin.Dispose();
    }

    [Fact]
    public async Task Rematerializing_ReplacesReferences()
    {
        var target = "folder/album/01.mp3";
        var music = new FakeFacetProvider("music", path => path == NodePath.Root
            ? MaterializationAttemptResult.Success(new FakeFacetData("library"))
            : MaterializationAttemptResult.Success(new FakeFacetData("t1"), references: [NodeReference.Source(Path(target))]));
        using var graph = CreateGraph(music);
        var (pin, result) = await graph.PinAndMaterializeAsync(Path(":music:/t1"));
        var holder = (IFNode)result.Node!;

        target = "folder/album/02.mp3";
        await graph.RematerializeAsync(holder.Path);

        Assert.Equal(Path("folder/album/02.mp3"), Assert.Single(holder.References).Target);
        Assert.Empty(await graph.FindReferencingAsync(Path("folder/album/01.mp3")));
        pin.Dispose();
    }

    public void Dispose() => _vfs.Dispose();

    /// <summary>
    /// A library at the root, <c>node:///:music:</c>, whose track <c>t1</c> references <c>folder/album/01.mp3</c> as source.
    /// </summary>
    private NodeGraph CreateGraph(bool isActive)
    {
        var music = new FakeFacetProvider("music", path => path == NodePath.Root
            ? MaterializationAttemptResult.Success(new FakeFacetData("library"))
            : path == Path(":music:/t1::")
                ? MaterializationAttemptResult.Success(new FakeFacetData("t1"), references: [NodeReference.Source(Path("folder/album/01.mp3"), isActive)])
                : MaterializationAttemptResult.None);
        return CreateGraph(music);
    }

    private NodeGraph CreateGraph(params IFacetProvider[] providers)
    {
        var fs = new FakeFacetProvider("fs", path => MaterializationAttemptResult.Success(new FakeFsData(path.Name, isFolder: false)));
        return new NodeGraph(new FakeCanonicalProvider(), new FacetProviderLocator([.. providers, fs]), _vfs, NullLogger<NodeGraph>.Instance);
    }

    /// <summary>
    /// The samples of the source walk table, without cleanup, so nodes can be checked without pinning them.
    /// </summary>
    private NodeGraph CreateSampleGraph()
    {
        var music = Provider("music", new()
        {
            ["folder/album"] = [],
            ["folder/album/01.mp3"] = [],
            ["folder/album:music:/track1::"] = [NodeReference.Source(Path("folder/album/01.mp3"))],
        });
        var lyrics = Provider("lyrics", new()
        {
            ["folder/album:music:/track1::"] = [],
            ["folder/album:music:/track1:lyrics:/line1::"] = [],
        });
        var xml = Provider("xml", new()
        {
            ["config.xml"] = [],
            ["config.xml:xml:/root::"] = [],
            ["config.xml:xml:/root/item::"] = [],
        });
        var video = Provider("video", new()
        {
            ["series"] = [],
            ["series:video:/ep1::"] = [NodeReference.Source(Path("series/ep1/ep1_1.avi")), NodeReference.Source(Path("series/ep1/ep1_2.avi"))],
        });
        return new NodeGraph(new FakeCanonicalProvider(), new FacetProviderLocator([music, lyrics, xml, video]), _vfs, NullLogger<NodeGraph>.Instance, new NodeGraphOptions(IsCleanupEnabled: false));
    }

    /// <returns>A provider giving its Facet to the given cnode paths, with the given references.</returns>
    private static FakeFacetProvider Provider(string facet, Dictionary<string, NodeReference[]> referencesByPath)
    {
        var references = referencesByPath.ToDictionary(entry => Path(entry.Key), entry => entry.Value);
        return new FakeFacetProvider(facet, path => references.TryGetValue(path, out var pathReferences)
            ? MaterializationAttemptResult.Success(new FakeFacetData($"{facet} of {path.Name}"), references: [.. pathReferences])
            : MaterializationAttemptResult.None);
    }

    private static NodePath Path(string path) => NodePath.Parse("node:///" + path);

    private readonly VirtualFileSystem _vfs = new(new MockFileSystem(), NullLogger<VirtualFileSystem>.Instance);
}
