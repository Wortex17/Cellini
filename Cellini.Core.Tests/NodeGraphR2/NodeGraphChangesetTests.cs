using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.NodeGraphR2;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.NodeGraphR2;

// Samples from design/NodeGraph.md, "Reactive graph"
public sealed class NodeGraphChangesetTests : IDisposable
{
    [Fact]
    public async Task DeletedChild_IsRemovedWithFNodesEvenIfRetained()
    {
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/cover.jpg", "folder/album/01.mp3"));
        var album = await ExpandAsync(graph, "folder/album", FacetFilter.Of("fs"));
        var cover = album.Children.Single(child => child.Name == "cover.jpg");

        await graph.ApplyChangesetAsync(new NodeChangeset { Deleted = [Path("folder/album/cover.jpg")] });

        Assert.True(cover.IsDetached);
        Assert.True(cover.FNodes.Count == 0 || cover.FNodes.All(fnode => fnode.IsDetached));
        Assert.Equal("01.mp3", Assert.Single(album.Children).Name);
    }

    [Fact]
    public async Task DeletedFNode_KeepsSubjectAndOtherFNodes()
    {
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/01.mp3"), FakeFacetProvider.ForPaths("music", "folder/album/01.mp3"));
        var album = await ExpandAsync(graph, "folder/album", FacetFilter.Of("fs", "music"));
        var track = Assert.Single(album.Children);

        await graph.ApplyChangesetAsync(new NodeChangeset { Deleted = [Path("folder/album/01.mp3:music:")] });

        Assert.False(track.IsDetached);
        Assert.Null(track.GetFNode("music"));
        Assert.NotNull(track.GetFNode("fs"));
    }

    [Fact]
    public async Task DeletedPinnedNode_IsRemoved_AndPinHoldsNewNodeOnceAdded()
    {
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/"));
        var (pin, result) = await graph.PinAndMaterializeAsync(Path("folder/album"), FacetFilter.Of("fs"));
        var album = result.Node!;

        await graph.ApplyChangesetAsync(new NodeChangeset { Deleted = [Path("folder/album")] });
        Assert.True(album.IsDetached);
        Assert.Null(graph.TryGetNode(Path("folder/album")));

        await graph.ApplyChangesetAsync(new NodeChangeset { Added = [Path("folder/album")] });
        var newAlbum = graph.TryGetNode(Path("folder/album"));
        Assert.NotNull(newAlbum);
        Assert.NotEqual(album.Id, newAlbum.Id);
        pin.Dispose();
    }

    [Fact]
    public async Task AddedInExpansion_AttemptsAllFacetsOfFilterIncludingImmediateOnes()
    {
        var fs = new FakeFacetProvider("fs", path => MaterializationAttemptResult.Success(new FakeFsData(path.Name, isFolder: path.Name == "album")));
        var music = FakeFacetProvider.ForPaths("music", "folder/album/02.mp3");
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/01.mp3"), fs, music);
        var album = await ExpandAsync(graph, "folder/album", FacetFilter.Of("fs", "music"));

        await graph.ApplyChangesetAsync(new NodeChangeset { Added = [Path("folder/album/02.mp3")] });

        var added = album.Children.Single(child => child.Name == "02.mp3");
        Assert.NotNull(added.GetFNode("fs"));
        Assert.NotNull(added.GetFNode("music"));
        Assert.Contains(Path("folder/album/02.mp3"), fs.Attempts);
        await graph.CleanUpAsync();
        Assert.False(added.IsDetached); // Retained by the expansion
    }

    [Fact]
    public async Task AddedOutsideExpansions_IsIgnored()
    {
        var fs = FakeFacetProvider.ForPaths("fs", "folder/other/x.txt");
        using var graph = CreateGraph(new FakeCanonicalProvider(), fs);

        await graph.ApplyChangesetAsync(new NodeChangeset { Added = [Path("folder/other/x.txt")] });

        Assert.Null(graph.TryGetNode(Path("folder")));
        Assert.Empty(fs.Attempts);
    }

    [Fact]
    public async Task RenameInRangeOfExpansion_MovesNodeAndKeepsIt()
    {
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/01.mp3"));
        var album = await ExpandAsync(graph, "folder/album", FacetFilter.Of("fs"));
        var track = Assert.Single(album.Children);
        var trackChanges = new List<NodeChangeKinds>();
        track.Changed += (_, e) => trackChanges.Add(e.Kinds);

        await graph.ApplyChangesetAsync(new NodeChangeset { Renamed = [new(Path("folder/album/01.mp3"), Path("folder/album/01 - Intro.mp3"))] });
        await graph.CleanUpAsync();

        Assert.False(track.IsDetached);
        Assert.Equal(Path("folder/album/01 - Intro.mp3"), track.Path);
        Assert.Same(track, graph.TryGetNode(Path("folder/album/01 - Intro.mp3")));
        Assert.Same(track.GetFNode("fs"), graph.TryGetNode(Path("folder/album/01 - Intro.mp3:fs:")));
        Assert.Null(graph.TryGetNode(Path("folder/album/01.mp3")));
        Assert.Contains(trackChanges, kinds => kinds.HasFlag(NodeChangeKinds.Path));
    }

    [Fact]
    public async Task RenameOutOfExpansion_IsTreatedAsDelete()
    {
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/01.mp3", "elsewhere/"));
        var album = await ExpandAsync(graph, "folder/album", FacetFilter.Of("fs"));
        using var elsewhere = graph.Pin(Path("elsewhere"));
        await graph.MaterializeAsync(Path("elsewhere"), FacetFilter.Of("fs"));
        var track = Assert.Single(album.Children);

        await graph.ApplyChangesetAsync(new NodeChangeset { Renamed = [new(Path("folder/album/01.mp3"), Path("elsewhere/01.mp3"))] });

        Assert.True(track.IsDetached);
        Assert.Null(graph.TryGetNode(Path("elsewhere/01.mp3")));
    }

    [Fact]
    public async Task RenameOfFolder_MovesSubtreeWithPrivateTrees()
    {
        var music = FakeFacetProvider.ForPaths("music", "folder/album");
        music.PrivateChildren[Path("folder/album:music:")] = ["track1"];
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/"), music);
        var folder = await ExpandAsync(graph, "folder", FacetFilter.Of("fs", "music"));
        var album = Assert.Single(folder.Children);
        using var tracksPin = graph.Pin(Path("folder/album:music:"), expansion: new ExpansionQuery(FacetFilter.None));
        await WaitUntilAsync(() => album.GetFNode("music")?.ChildrenState == ChildrenListingState.Listed);
        var track = Assert.Single(album.GetFNode("music")!.Children);
        // Pins do not follow renames, so the expansion of the tracks stops. This pin waits for the track at its new path
        using var movedTrackPin = graph.Pin(Path("folder/album2:music:/track1::"));

        await graph.ApplyChangesetAsync(new NodeChangeset { Renamed = [new(Path("folder/album"), Path("folder/album2"))] });

        Assert.False(album.IsDetached);
        Assert.Equal(Path("folder/album2"), album.Path);
        Assert.Same(track, graph.TryGetNode(Path("folder/album2:music:/track1::")));
        Assert.Equal(Path("folder/album2:music:/track1::"), track.Path);
    }

    [Fact]
    public async Task RenameOfPinnedNode_IsTreatedAsDelete_AndPinWaits()
    {
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/album/"));
        var (pin, result) = await graph.PinAndMaterializeAsync(Path("folder/album"), FacetFilter.Of("fs"));

        await graph.ApplyChangesetAsync(new NodeChangeset { Renamed = [new(Path("folder/album"), Path("folder/album2"))] });

        Assert.True(result.Node!.IsDetached);
        Assert.Null(graph.TryGetNode(Path("folder/album2")));
        pin.Dispose();
    }

    [Fact]
    public async Task RenameOntoKnownNode_DeletesTargetFirst()
    {
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/a", "folder/b"));
        var folder = await ExpandAsync(graph, "folder", FacetFilter.Of("fs"));
        var a = folder.Children.Single(child => child.Name == "a");
        var b = folder.Children.Single(child => child.Name == "b");

        await graph.ApplyChangesetAsync(new NodeChangeset { Renamed = [new(Path("folder/a"), Path("folder/b"))] });

        Assert.True(b.IsDetached);
        Assert.Same(a, graph.TryGetNode(Path("folder/b")));
    }

    [Fact]
    public async Task Rename_DoesNotAttemptNewFacets()
    {
        var music = FakeFacetProvider.ForPaths("music", "folder/x.mp3");
        using var graph = CreateGraph(new FakeCanonicalProvider("folder/x.txt"), music);
        var folder = await ExpandAsync(graph, "folder", FacetFilter.Of("fs", "music"));
        var attemptsBefore = music.Attempts.Count;

        await graph.ApplyChangesetAsync(new NodeChangeset { Renamed = [new(Path("folder/x.txt"), Path("folder/x.mp3"))] });

        Assert.Equal(attemptsBefore, music.Attempts.Count);
        Assert.Null(((ICNode)graph.TryGetNode(Path("folder/x.mp3"))!).GetFNode("music"));
    }

    [Fact]
    public async Task Dirtied_RematerializesAndLetsProvidersKeepReplaceOrDrop()
    {
        var keepFs = false;
        var giveMusic = true;
        var fs = new FakeFacetProvider("fs", path => keepFs ? MaterializationAttemptResult.Unchanged : MaterializationAttemptResult.Success(new FakeFsData(path.Name, isFolder: false)));
        var music = new FakeFacetProvider("music", path => giveMusic ? MaterializationAttemptResult.Success(new FakeFacetData("track")) : MaterializationAttemptResult.None);
        using var graph = CreateGraph(new FakeCanonicalProvider(), fs, music);
        var (pin, result) = await graph.PinAndMaterializeAsync(Path("folder/01.mp3"), FacetFilter.Of("fs", "music"));
        var track = (ICNode)result.Node!;
        var fsNode = track.GetFNode("fs")!;
        var oldFsData = fsNode.Data;

        keepFs = true;
        giveMusic = false;
        await graph.ApplyChangesetAsync(new NodeChangeset { Dirtied = [Path("folder/01.mp3")] });

        Assert.Same(fsNode, track.GetFNode("fs"));
        Assert.Same(oldFsData, fsNode.Data);
        Assert.Null(track.GetFNode("music"));

        keepFs = false;
        await graph.RematerializeAsync(Path("folder/01.mp3"));
        Assert.Same(fsNode, track.GetFNode("fs"));
        Assert.NotSame(oldFsData, fsNode.Data);
        Assert.True(((FakeFsData)oldFsData).IsDisposed);
        pin.Dispose();
    }

    [Fact]
    public async Task AppliedChangeset_IsRaisedAsReported()
    {
        using var graph = CreateGraph(new FakeCanonicalProvider());
        var changeset = new NodeChangeset { Renamed = [new(Path("unknown/a"), Path("unknown/b"))] };
        var raised = new List<NodeChangeset>();
        graph.ChangesetApplied += (_, e) => raised.Add(e.Changeset);

        await graph.ApplyChangesetAsync(changeset);

        Assert.Same(changeset, Assert.Single(raised));
    }

    [Fact]
    public async Task ReportingProvider_PushesChangesetsIntoGraph()
    {
        var canonical = new FakeCanonicalProvider("folder/album/cover.jpg");
        using var graph = CreateGraph(canonical);
        var album = await ExpandAsync(graph, "folder/album", FacetFilter.Of("fs"));
        var applied = new TaskCompletionSource();
        graph.ChangesetApplied += (_, _) => applied.TrySetResult();

        canonical.Report(new NodeChangeset { Deleted = [Path("folder/album/cover.jpg")] });
        await applied.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Empty(album.Children);
    }

    [Fact]
    public async Task OvertakenListing_RunsAgainOnce()
    {
        var canonical = new FakeCanonicalProvider("folder/a.txt");
        using var graph = CreateGraph(canonical);
        var (folderPin, result) = await graph.PinAndMaterializeAsync(Path("folder"), FacetFilter.Of("fs"));
        var folder = (ICNode)result.Node!;
        canonical.Gate = new TaskCompletionSource();
        using var expansion = graph.Pin(folder.Path, expansion: new ExpansionQuery(FacetFilter.Of("fs")));
        await WaitUntilAsync(() => canonical.Listings.Count == 1);

        // A file arrives while the listing runs, which the listing may have missed
        canonical.Add("folder/b.txt");
        await graph.ApplyChangesetAsync(new NodeChangeset { Added = [Path("folder/b.txt")] });
        canonical.Gate.SetResult();
        await WaitUntilAsync(() => canonical.Listings.Count == 2 && folder.ChildrenState == ChildrenListingState.Listed);

        Assert.Equal(["a.txt", "b.txt"], folder.Children.Select(child => child.Name).Order().ToArray());
        await graph.CleanUpAsync();
        Assert.Equal(2, canonical.Listings.Count);
        folderPin.Dispose();
    }

    public void Dispose() => _vfs.Dispose();

    /// <summary>
    /// Pins and materializes a folder for the whole test, and expands it.
    /// </summary>
    private static async Task<ICNode> ExpandAsync(NodeGraph graph, string path, FacetFilter filter)
    {
        var (_, result) = await graph.PinAndMaterializeAsync(Path(path), FacetFilter.Of("fs"));
        var node = Assert.IsAssignableFrom<ICNode>(result.Node);
        graph.Pin(node.Path, expansion: new ExpansionQuery(filter));
        await WaitUntilAsync(() => node.ChildrenState == ChildrenListingState.Listed);
        return node;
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
        var withFs = providers.Any(provider => provider.Facets.Contains("fs"))
            ? providers
            : [.. providers, new FakeFacetProvider("fs", path => MaterializationAttemptResult.Success(new FakeFsData(path.Name, isFolder: true)))];
        return new NodeGraph(canonical, new FacetProviderLocator(withFs), _vfs, NullLogger<NodeGraph>.Instance);
    }

    private static NodePath Path(string path) => NodePath.Parse("node:///" + path);

    private readonly VirtualFileSystem _vfs = new(new MockFileSystem(), NullLogger<VirtualFileSystem>.Instance);
}
