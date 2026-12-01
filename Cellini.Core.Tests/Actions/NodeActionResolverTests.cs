using Cellini.Core.Actions;
using Cellini.Core.NodeGraphR2;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Cellini.Core.Tests.Actions;

public class NodeActionResolverTests
{
    [Fact]
    public async Task GetActions_CollectsProvidersOrderedByOrder()
    {
        using var nodes = new NodeActionTestNodes("a.txt");
        var node = await nodes.GetAsync("a.txt");
        var resolver = new NodeActionResolver([new CountingProvider("late", order: 10), new CountingProvider("early", order: 1)], NullLogger<NodeActionResolver>.Instance);

        var actions = await resolver.GetActionsAsync([node], NodeActionContext.Empty);

        Assert.Equal(["early", "late"], actions.Select(action => action.Id));
    }

    [Fact]
    public async Task GetActions_SkipsFailingProvider()
    {
        using var nodes = new NodeActionTestNodes("a.txt");
        var node = await nodes.GetAsync("a.txt");
        var resolver = new NodeActionResolver([new FailingProvider(), new CountingProvider("works")], NullLogger<NodeActionResolver>.Instance);

        var actions = await resolver.GetActionsAsync([node], NodeActionContext.Empty);

        Assert.Equal(["works"], actions.Select(action => action.Id));
    }

    [Fact]
    public async Task GetActions_CachesUntilNodesOrContextChange()
    {
        using var nodes = new NodeActionTestNodes("a.txt", "b.txt");
        var a = await nodes.GetAsync("a.txt");
        var b = await nodes.GetAsync("b.txt");
        var provider = new CountingProvider("action");
        var resolver = new NodeActionResolver([provider], NullLogger<NodeActionResolver>.Instance);

        await resolver.GetActionsAsync([a, b], NodeActionContext.Empty);
        await resolver.GetActionsAsync([a, b], NodeActionContext.Empty);
        var countForSameNodes = provider.CallCount;
        await resolver.GetActionsAsync([b, a], NodeActionContext.Empty);
        await resolver.GetActionsAsync([a, b], new NodeActionContext(null, null));

        Assert.Equal(1, countForSameNodes);
        Assert.Equal(3, provider.CallCount);
    }

    [Fact]
    public async Task GetActions_ResolvesAgainWhenFacetDataWasReplaced()
    {
        using var nodes = new NodeActionTestNodes("a.txt");
        var node = await nodes.GetAsync("a.txt");
        var provider = new CountingProvider("action");
        var resolver = new NodeActionResolver([provider], NullLogger<NodeActionResolver>.Instance);

        await resolver.GetActionsAsync([node], NodeActionContext.Empty);
        await nodes.Graph.RematerializeAsync(node.Path);
        await resolver.GetActionsAsync([node], NodeActionContext.Empty);

        Assert.Equal(2, provider.CallCount);
    }

    [Fact]
    public async Task GetActions_ResolvesAgainAfterCacheLifetime()
    {
        using var nodes = new NodeActionTestNodes("a.txt");
        var node = await nodes.GetAsync("a.txt");
        var provider = new CountingProvider("action");
        var time = new FakeTimeProvider();
        var resolver = new NodeActionResolver([provider], NullLogger<NodeActionResolver>.Instance, time);

        await resolver.GetActionsAsync([node], NodeActionContext.Empty);
        time.Advance(NodeActionResolver.CacheLifetime);
        await resolver.GetActionsAsync([node], NodeActionContext.Empty);

        Assert.Equal(2, provider.CallCount);
    }

    [Fact]
    public async Task GetActions_NoNodesHaveNoActions()
    {
        var provider = new CountingProvider("action");
        var resolver = new NodeActionResolver([provider], NullLogger<NodeActionResolver>.Instance);

        var actions = await resolver.GetActionsAsync([], NodeActionContext.Empty);

        Assert.Empty(actions);
        Assert.Equal(0, provider.CallCount);
    }

    private sealed class CountingProvider(string id, int order = 0) : INodeActionProvider
    {
        public int CallCount { get; private set; }

        public string Name => id;

        public ValueTask<IReadOnlyList<NodeAction>> GetActionsAsync(IReadOnlyList<INode> nodes, NodeActionContext context, CancellationToken cancellationToken)
        {
            CallCount++;
            return ValueTask.FromResult<IReadOnlyList<NodeAction>>([new NodeAction(id, id, nodes, (_, _) => Task.CompletedTask) { Order = order }]);
        }
    }

    private sealed class FailingProvider : INodeActionProvider
    {
        public string Name => "Failing";

        public ValueTask<IReadOnlyList<NodeAction>> GetActionsAsync(IReadOnlyList<INode> nodes, NodeActionContext context, CancellationToken cancellationToken)
            => throw new InvalidOperationException("Provider failure for the test");
    }
}
