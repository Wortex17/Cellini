using System.Diagnostics;
using Cellini.Core.NodeGraphR2;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Development;

/// <summary>
/// Wraps a cnode provider so that every listing takes at least a <see cref="MinimumDiscoveryTime"/>, eg. to see loading hints as on a busy disk.
/// </summary>
/// <remarks>
/// Only waits for the time the wrapped provider did not take already, so slow listings stay as slow as they are.
/// Waiting stops when the listing is cancelled, which disposes what the listing owns. Changesets of the wrapped provider are passed through.
/// A development aid, enabled by <c>--dev-min-discovery-time</c>, see docs/CommandLine.md.
/// </remarks>
public sealed class MinimumListingTimeCanonicalNodeProvider : ICanonicalNodeProvider, INodeChangeReporter, IDisposable
{
    public ICanonicalNodeProvider InnerProvider { get; }

    public MinimumDiscoveryTime MinimumTime { get; }

    public IReadOnlyCollection<string> ImmediateFacets => InnerProvider.ImmediateFacets;

    public string RootDisplayName => InnerProvider.RootDisplayName;

    public event EventHandler<NodeChangeset>? ChangesetReported;

    public MinimumListingTimeCanonicalNodeProvider(ICanonicalNodeProvider innerProvider, MinimumDiscoveryTime minimumTime, ILogger<MinimumListingTimeCanonicalNodeProvider> logger)
    {
        InnerProvider = innerProvider;
        MinimumTime = minimumTime;
        _logger = logger;
        if (innerProvider is INodeChangeReporter reporter)
            reporter.ChangesetReported += HandleChangesetReported;
        _logger.LogDebug("Slowing down listings of {ProviderType} to at least {MinimumDiscoveryTime}", innerProvider.GetType().Name, minimumTime.ToString());
    }

    public async ValueTask<CNodeList> ListAsync(NodePath cnodePath, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var list = await InnerProvider.ListAsync(cnodePath, query, vfsProbe, cancellationToken);
        var rest = MinimumTime.PickDuration(Random.Shared) - stopwatch.Elapsed;
        if (rest <= TimeSpan.Zero)
            return list;

        _logger.LogTrace("Delaying the listing of {Path} by {DelayMilliseconds:0} ms", cnodePath, rest.TotalMilliseconds);
        try
        {
            await Task.Delay(rest, cancellationToken);
        }
        catch
        {
            // The graph never sees the list, so nothing else disposes what it owns
            list.Handle?.Dispose();
            foreach (var immediateFacet in list.Entries.SelectMany(entry => entry.ImmediateFacets))
                immediateFacet.Data.Dispose();
            throw;
        }
        return list;
    }

    public void Dispose()
    {
        if (InnerProvider is INodeChangeReporter reporter)
            reporter.ChangesetReported -= HandleChangesetReported;
    }

    private void HandleChangesetReported(object? sender, NodeChangeset changeset) => ChangesetReported?.Invoke(this, changeset);

    private readonly ILogger<MinimumListingTimeCanonicalNodeProvider> _logger;
}
