using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.NodeGraphR2;
using Cellini.Core.NodeGraphR2.FileSystem;
using Cellini.Core.VFS;
using Cellini.Testkit.Synthetic;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.NodeGraphR2.FileSystem;

// The synthetic cnode provider of Cellini.Testkit in a graph, as the perf checks will use it
public sealed class SyntheticProvidersTests : IDisposable
{
    [Fact]
    public async Task Expansion_ListsGeneratedFilesAndFoldersWithFs()
    {
        var (graph, _) = CreateGraph(new SyntheticFolder("root") { Folders = [new SyntheticFolder("huge", FileCount: 5_000) { GeneratedFolderCount = 20 }] });
        using var _ = graph;

        var huge = await ExpandAsync(graph, SyntheticCanonicalNodeProvider.GetPath("huge"), new ExpansionQuery(FacetFilter.Of("fs")));

        Assert.Equal(5_020, huge.Children.Count);
        Assert.All(huge.Children, child => Assert.IsType<FsFacetData>(child.GetFNode("fs")!.Data));
        Assert.Equal(20, huge.Children.Count(child => ((FsFacetData)child.GetFNode("fs")!.Data).IsContainer));
    }

    [Fact]
    public async Task Expansion_WithFoldersOnly_ListsGeneratedFolders()
    {
        var (graph, _) = CreateGraph(new SyntheticFolder("root") { Folders = [new SyntheticFolder("many", FileCount: 100) { GeneratedFolderCount = 7 }] });
        using var _ = graph;

        var many = await ExpandAsync(graph, SyntheticCanonicalNodeProvider.GetPath("many"), new ExpansionQuery(FacetFilter.Of("fs"), VFSCanonicalNodeProvider.FoldersOnly));

        Assert.Equal(7, many.Children.Count);
    }

    [Fact]
    public async Task Generation_IsTheSameForEveryInstance()
    {
        var tree = new SyntheticFolder("root") { Folders = [new SyntheticFolder("small", FileCount: 50)] };
        var (first, _) = CreateGraph(tree);
        var (second, _) = CreateGraph(tree);
        using var firstGraph = first;
        using var secondGraph = second;

        var firstNames = (await ExpandAsync(first, SyntheticCanonicalNodeProvider.GetPath("small"), new ExpansionQuery(FacetFilter.Of("fs")))).Children.Select(child => child.Name).Order();
        var secondNames = (await ExpandAsync(second, SyntheticCanonicalNodeProvider.GetPath("small"), new ExpansionQuery(FacetFilter.Of("fs")))).Children.Select(child => child.Name).Order();

        Assert.Equal(firstNames, secondNames);
    }

    [Fact]
    public async Task ChangeFiles_IsReportedAsChangeset()
    {
        var (graph, provider) = CreateGraph(new SyntheticFolder("root") { Folders = [new SyntheticFolder("small", FileCount: 10)] });
        using var _ = graph;
        var small = await ExpandAsync(graph, SyntheticCanonicalNodeProvider.GetPath("small"), new ExpansionQuery(FacetFilter.Of("fs")));
        var applied = new TaskCompletionSource();
        graph.ChangesetApplied += (_, _) => applied.TrySetResult();

        provider.ChangeFiles(small.Path, addCount: 3, removeCount: 2);
        await applied.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(11, small.Children.Count);
        Assert.Equal(3, small.Children.Count(child => child.Name.StartsWith("added_", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task UnknownFolder_CannotBeMaterialized()
    {
        var (graph, _) = CreateGraph(new SyntheticFolder("root"));
        using var _ = graph;

        var result = await graph.MaterializeAsync(SyntheticCanonicalNodeProvider.GetPath("missing"), FacetFilter.Of("fs"));

        Assert.False(result.IsSuccess);
    }

    public void Dispose() => _vfs.Dispose();

    private static async Task<ICNode> ExpandAsync(NodeGraph graph, NodePath path, ExpansionQuery expansion)
    {
        var (_, result) = await graph.PinAndMaterializeAsync(path, FacetFilter.Of("fs"));
        var folder = Assert.IsAssignableFrom<ICNode>(result.Node);
        graph.Pin(folder.Path, expansion: expansion);
        for (var attempt = 0; attempt < 500 && folder.ChildrenState != ChildrenListingState.Listed; attempt++)
            await Task.Delay(10);
        Assert.Equal(ChildrenListingState.Listed, folder.ChildrenState);
        return folder;
    }

    private (NodeGraph Graph, SyntheticCanonicalNodeProvider Provider) CreateGraph(SyntheticFolder root)
    {
        var provider = new SyntheticCanonicalNodeProvider(root);
        return (new NodeGraph(provider, new FacetProviderLocator([provider.CreateFsProvider()]), _vfs, NullLogger<NodeGraph>.Instance), provider);
    }

    private readonly VirtualFileSystem _vfs = new(new MockFileSystem(), NullLogger<VirtualFileSystem>.Instance);
}
