using System.Diagnostics;
using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.Development;
using Cellini.Core.NodeGraphR2;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.NodeGraphR2;

public sealed class MinimumListingTimeCanonicalNodeProviderTests : IDisposable
{
    [Fact]
    public async Task Listing_TakesAtLeastTheMinimumTime()
    {
        using var provider = Wrap(new FakeCanonicalProvider("a/b.txt"), TimeSpan.FromMilliseconds(200));
        using var reader = _vfs.CreateReader(new VFSReason("test", ""));
        var stopwatch = Stopwatch.StartNew();

        var list = await provider.ListAsync(NodePath.Parse("node:///a"), new ExpansionQuery(FacetFilter.Of("fs")), reader, CancellationToken.None);

        Assert.True(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(190), $"Took {stopwatch.Elapsed}");
        Assert.Equal("b.txt", Assert.Single(list.Entries).Name);
    }

    [Fact]
    public async Task CancelledListing_StopsWaiting()
    {
        using var provider = Wrap(new FakeCanonicalProvider("a/b.txt"), TimeSpan.FromSeconds(30));
        using var reader = _vfs.CreateReader(new VFSReason("test", ""));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await provider.ListAsync(NodePath.Parse("node:///a"), new ExpansionQuery(FacetFilter.Of("fs")), reader, cancellation.Token));
    }

    [Fact]
    public void Changesets_ArePassedThrough()
    {
        var inner = new FakeCanonicalProvider();
        using var provider = Wrap(inner, TimeSpan.FromMilliseconds(1));
        var reported = new List<NodeChangeset>();
        provider.ChangesetReported += (_, changeset) => reported.Add(changeset);
        var changeset = new NodeChangeset { Deleted = [NodePath.Parse("node:///a")] };

        inner.Report(changeset);

        Assert.Same(changeset, Assert.Single(reported));
        Assert.Equal(inner.RootDisplayName, provider.RootDisplayName);
    }

    public void Dispose() => _vfs.Dispose();

    private static MinimumListingTimeCanonicalNodeProvider Wrap(ICanonicalNodeProvider inner, TimeSpan time)
    {
        return new MinimumListingTimeCanonicalNodeProvider(inner, new MinimumDiscoveryTime(time), NullLogger<MinimumListingTimeCanonicalNodeProvider>.Instance);
    }

    private readonly VirtualFileSystem _vfs = new(new MockFileSystem(), NullLogger<VirtualFileSystem>.Instance);
}
