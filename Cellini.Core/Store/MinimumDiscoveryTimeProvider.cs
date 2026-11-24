using System.Diagnostics;
using Cellini.Core.Nodes;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Store;

/// <summary>
/// Wraps a root provider so that every discovery call takes at least a <see cref="MinimumDiscoveryTime"/>, eg. to see loading hints as on a busy disk.
/// </summary>
/// <remarks>
/// Only waits for the time the wrapped provider did not take already, so slow calls stay as slow as they are.
/// Waiting stops when the call is cancelled. Observation is passed through unchanged.
/// A development aid, enabled by <c>--dev-min-discovery-time</c>, see docs/CommandLine.md.
/// </remarks>
public sealed class MinimumDiscoveryTimeProvider : INodeRootProvider
{
    public INodeRootProvider InnerProvider { get; }

    public MinimumDiscoveryTime MinimumTime { get; }

    public MinimumDiscoveryTimeProvider(INodeRootProvider innerProvider, MinimumDiscoveryTime minimumTime, ILogger<MinimumDiscoveryTimeProvider> logger)
    {
        InnerProvider = innerProvider;
        MinimumTime = minimumTime;
        _logger = logger;
        _logger.LogDebug("Slowing down discovery of {ProviderName} to at least {MinimumDiscoveryTime}", innerProvider.Name, minimumTime.ToString());
    }

    public string Name => InnerProvider.Name;

    public string Scheme => InnerProvider.Scheme;

    public NodeAttributes DescribeRoot() => InnerProvider.DescribeRoot();

    public async ValueTask<NodeDescriptor?> DiscoverChildAsync(Node parent, string segment, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var descriptor = await InnerProvider.DiscoverChildAsync(parent, segment, cancellationToken);
        await WaitForRestAsync(stopwatch, parent, cancellationToken);
        return descriptor;
    }

    public async ValueTask<IReadOnlyList<NodeDescriptor>> DiscoverChildrenAsync(Node parent, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var descriptors = await InnerProvider.DiscoverChildrenAsync(parent, cancellationToken);
        await WaitForRestAsync(stopwatch, parent, cancellationToken);
        return descriptors;
    }

    public void StartObservingNode(Node node, INodeStore store) => InnerProvider.StartObservingNode(node, store);

    public void StopObservingNode(Node node) => InnerProvider.StopObservingNode(node);

    private async Task WaitForRestAsync(Stopwatch stopwatch, Node parent, CancellationToken cancellationToken)
    {
        var rest = MinimumTime.PickDuration(Random.Shared) - stopwatch.Elapsed;
        if (rest <= TimeSpan.Zero)
            return;
        _logger.LogTrace("Delaying discovery in {NodePath} by {DelayMilliseconds:0} ms", parent.Path, rest.TotalMilliseconds);
        await Task.Delay(rest, cancellationToken);
    }

    private readonly ILogger<MinimumDiscoveryTimeProvider> _logger;
}
