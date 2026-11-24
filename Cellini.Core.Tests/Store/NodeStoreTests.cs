using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.Store;

public class NodeStoreTests
{
    [Fact]
    public async Task ResolveAsync_SelfDiscoversAncestorsWithoutListingThem()
    {
        var provider = new InMemoryNodeProvider("a/", "a/b/", "a/b/c.txt");
        var store = new NodeStore(provider, NullLogger<NodeStore>.Instance);

        var result = await store.ResolveAsync(NodePath.Parse("mem:///a/b/c.txt"));

        Assert.True(result.IsSuccess);
        Assert.Equal("c.txt", result.Node.Attributes.DisplayName);
        Assert.Equal(NodeChildrenState.NotDiscovered, result.Node.Parent!.ChildrenState);
        Assert.Equal(0, provider.ChildrenDiscoveryCount);
    }

    [Fact]
    public async Task ResolveAsync_ReturnsSameInstance()
    {
        var store = new NodeStore(new InMemoryNodeProvider("a/"), NullLogger<NodeStore>.Instance);

        var first = await store.ResolveAsync(NodePath.Parse("mem:///a"));
        var second = await store.ResolveAsync(NodePath.Parse("mem:///a"));

        Assert.Same(first.Node, second.Node);
        Assert.Same(first.Node, store.TryGetNode(first.Node!.Id));
    }

    [Fact]
    public async Task ResolveAsync_ReportsNotFoundWithClosestNode()
    {
        var store = new NodeStore(new InMemoryNodeProvider("a/"), NullLogger<NodeStore>.Instance);

        var result = await store.ResolveAsync(NodePath.Parse("mem:///a/missing/deeper"));

        Assert.False(result.IsSuccess);
        Assert.Equal(NodeErrorKind.NotFound, result.Error.Kind);
        Assert.Equal(NodePath.Parse("mem:///a"), result.ClosestNode!.Path);
    }

    [Fact]
    public async Task ResolveAsync_RejectsOtherSchemes()
    {
        var store = new NodeStore(new InMemoryNodeProvider(), NullLogger<NodeStore>.Instance);

        var result = await store.ResolveAsync(NodePath.Parse("vfs:///a"));

        Assert.Equal(NodeErrorKind.InvalidPath, result.Error!.Kind);
    }

    [Fact]
    public async Task VisitedLease_DiscoversAndObservesChildren()
    {
        var provider = new InMemoryNodeProvider("a/", "a/x.txt", "a/sub/");
        var store = new NodeStore(provider, NullLogger<NodeStore>.Instance);
        var node = (await store.ResolveAsync(NodePath.Parse("mem:///a"))).Node!;

        using (store.AcquireViewState(this, node, NodeViewState.Visited))
        {
            await WaitUntil(() => node.ChildrenState == NodeChildrenState.Discovered && !node.IsDiscoveringChildren);

            Assert.Equal(["x.txt", "sub"], node.Children.Select(child => child.Attributes.DisplayName));
            Assert.Contains(node, provider.ObservedNodes);
        }
        Assert.DoesNotContain(node, provider.ObservedNodes);
    }

    [Fact]
    public async Task SeenLease_DoesNotDiscoverChildren()
    {
        var provider = new InMemoryNodeProvider("a/");
        var store = new NodeStore(provider, NullLogger<NodeStore>.Instance);
        var node = (await store.ResolveAsync(NodePath.Parse("mem:///a"))).Node!;

        using var lease = store.AcquireViewState(this, node, NodeViewState.Seen);
        await Task.Delay(50);

        Assert.Equal(NodeChildrenState.NotDiscovered, node.ChildrenState);
        Assert.Empty(provider.ObservedNodes);
    }

    [Fact]
    public async Task InvalidateChildren_KeepsInstancesAndDetachesRemoved()
    {
        var provider = new InMemoryNodeProvider("a/", "a/keep.txt", "a/gone.txt");
        var store = new NodeStore(provider, NullLogger<NodeStore>.Instance, TimeSpan.FromMilliseconds(1));
        var node = (await store.ResolveAsync(NodePath.Parse("mem:///a"))).Node!;
        using var lease = store.AcquireViewState(this, node, NodeViewState.Visited);
        await WaitUntil(() => node.Children.Count == 2);
        var kept = node.Children[0];
        var gone = node.Children[1];

        provider.Entries.Remove("a/gone.txt");
        provider.Entries.Add("a/new.txt");
        store.InvalidateChildren(node);
        await WaitUntil(() => node.Children.Any(child => child.Attributes.DisplayName == "new.txt"));

        Assert.Same(kept, node.Children[0]);
        Assert.True(gone.IsDetached);
        Assert.Null(store.TryGetNode(gone.Path));
    }

    [Fact]
    public async Task Discovery_DetachesResolvedButUnlistedChildren()
    {
        var provider = new InMemoryNodeProvider("a/", "a/b/", "a/b/c/");
        var store = new NodeStore(provider, NullLogger<NodeStore>.Instance);
        var deepNode = (await store.ResolveAsync(NodePath.Parse("mem:///a/b/c"))).Node!;
        var parentNode = deepNode.Parent!.Parent!;

        provider.Entries.Remove("a/b/");
        provider.Entries.Remove("a/b/c/");
        using var lease = store.AcquireViewState(this, parentNode, NodeViewState.Visited);
        await WaitUntil(() => parentNode.ChildrenState == NodeChildrenState.Discovered);

        Assert.True(deepNode.IsDetached);
    }

    [Fact]
    public async Task Discovery_ReportsAccessDenied()
    {
        var provider = new InMemoryNodeProvider("a/");
        provider.AccessDeniedFolders.Add("a/");
        var store = new NodeStore(provider, NullLogger<NodeStore>.Instance);
        var node = (await store.ResolveAsync(NodePath.Parse("mem:///a"))).Node!;

        using var lease = store.AcquireViewState(this, node, NodeViewState.Visited);
        await WaitUntil(() => node.ChildrenState == NodeChildrenState.Failed);

        Assert.Equal(NodeErrorKind.AccessDenied, node.ChildrenError!.Kind);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var timeout = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > timeout)
                throw new TimeoutException("Condition was not met in time.");
            await Task.Delay(5);
        }
    }
}
