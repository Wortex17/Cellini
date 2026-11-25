using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Store;

/// <remarks>
/// Owned by whoever creates it, which disposes it before the providers.
/// Disposing stops observing every node and cancels running discovery; leases taken afterwards do nothing.
/// </remarks>
public sealed class NodeStore : INodeStore, IDisposable
{
    public string Scheme { get; }

    public Node RootNode { get; }

    /// <param name="invalidationDelay">How long to wait after <see cref="InvalidateChildren"/> before rediscovering, so bursts of changes cause one discovery. Defaults to 150ms.</param>
    public NodeStore(INodeRootProvider rootProvider, ILogger<NodeStore> logger, TimeSpan? invalidationDelay = null)
    {
        _logger = logger;
        Scheme = rootProvider.Scheme;
        _invalidationDelay = invalidationDelay ?? TimeSpan.FromMilliseconds(150);
        RootNode = new Node(NodePath.CreateRoot(Scheme), null, rootProvider, rootProvider.DescribeRoot());
        _nodesById.Add(RootNode.Id, RootNode);
        _nodesByPath.Add(RootNode.Path, RootNode);
        _logger.LogDebug("Created the node store for {Scheme} with root provider {RootProvider}", Scheme, rootProvider.GetType().Name);
    }

    public Node? TryGetNode(Guid nodeId)
    {
        lock (_lock)
            return _nodesById.GetValueOrDefault(nodeId);
    }

    public Node? TryGetNode(NodePath path)
    {
        lock (_lock)
            return _nodesByPath.GetValueOrDefault(path);
    }

    public async Task<NodeResolveResult> ResolveAsync(NodePath path, CancellationToken cancellationToken = default)
    {
        var result = await ResolveInternalAsync(path, cancellationToken);
        if (result.IsSuccess)
            _logger.LogTrace("Resolved {NodePath}", path);
        else
            _logger.LogDebug("Could not resolve {NodePath}: {ErrorKind} {ErrorMessage}", path, result.Error.Kind, result.Error.Message);
        return result;
    }

    public IDisposable AcquireViewState(object visitor, Node node, NodeViewState state)
    {
        lock (_lock)
        {
            if (node.IsDetached || _isDisposed)
                return _detachedLease;

            node.ViewStates.Add((visitor, state));
            // Every view state a visitor reports needs the children
            var addsChildrenDemand = node.Attributes.IsContainer;
            if (addsChildrenDemand && ++node.ChildrenDemandCount == 1)
            {
                _logger.LogTrace("Started observing {NodePath}", node.Path);
                node.Owner.StartObservingNode(node, this);
                // Children of unobserved nodes may be stale, so refresh on every first demand
                RequestChildrenDiscovery(node, isDelayed: false);
            }
            return new ViewStateLease(this, node, visitor, state, addsChildrenDemand);
        }
    }

    public void InvalidateChildren(Node node)
    {
        lock (_lock)
        {
            // Unobserved nodes get rediscovered on their next demand anyway
            if (!node.IsDetached && !_isDisposed && node.ChildrenDemandCount > 0)
            {
                _logger.LogTrace("Invalidated the children of {NodePath}", node.Path);
                RequestChildrenDiscovery(node, isDelayed: true);
            }
        }
    }

    public bool RenameChild(Node parent, string oldSegment, string newSegment)
    {
        if (oldSegment == newSegment)
            return false;

        var changes = new NodeChangeCollector();
        lock (_lock)
        {
            if (parent.IsDetached || _isDisposed || !parent.KnownChildrenBySegment.TryGetValue(oldSegment, out var child))
            {
                _logger.LogTrace("Not re-keying '{OldSegment}' in {NodePath}, as it is not known", oldSegment, parent.Path);
                return false;
            }

            // The renamed child replaces what was there, eg. a file renamed onto an existing one
            if (parent.KnownChildrenBySegment.TryGetValue(newSegment, out var replacedChild))
                Detach(replacedChild, changes);

            var oldPath = child.Path;
            parent.KnownChildrenBySegment.Remove(oldSegment);
            parent.KnownChildrenBySegment.Add(newSegment, child);
            Rekey(child, parent.Path.Append(newSegment), changes);
            _logger.LogDebug("Re-keyed {OldNodePath} to {NodePath}", oldPath, child.Path);
        }
        changes.Raise();
        return true;
    }

    /// <summary>
    /// Stops observing every observed node and cancels running discoveries. Nodes stay readable, but nothing is discovered or observed anymore.
    /// </summary>
    /// <remarks>Dispose before the providers, so they are told to stop observing while they still can.</remarks>
    public void Dispose()
    {
        var cancellations = new List<CancellationTokenSource>();
        var observedNodeCount = 0;
        lock (_lock)
        {
            if (_isDisposed)
                return;
            _isDisposed = true;
            foreach (var node in _nodesById.Values)
            {
                if (node.ChildrenDemandCount > 0)
                {
                    node.Owner.StopObservingNode(node);
                    observedNodeCount++;
                }
                if (node.ChildrenDiscoveryCancellation is { } cancellation)
                    cancellations.Add(cancellation);
            }
        }
        // Cancel outside the lock, as cancellation runs callbacks synchronously
        foreach (var cancellation in cancellations)
        {
            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The discovery finished meanwhile
            }
        }
        _logger.LogDebug("Disposed the node store for {Scheme}: stopped observing {ObservedNodeCount} nodes, cancelled {DiscoveryCount} discoveries",
            Scheme, observedNodeCount, cancellations.Count);
    }

    private async Task<NodeResolveResult> ResolveInternalAsync(NodePath path, CancellationToken cancellationToken)
    {
        if (path.Scheme != Scheme || path.Authority.Length > 0)
            return NodeResolveResult.Failure(new NodeError(NodeErrorKind.InvalidPath, $"'{path}' does not belong to this store. Expected a path like '{RootNode.Path}...'."), null);

        var node = RootNode;
        foreach (var segment in path.Segments)
        {
            // TODO Resolve Facet steps once Facet providers exist
            if (segment.IsFacetStep)
                return NodeResolveResult.Failure(new NodeError(NodeErrorKind.NotFound, $"The Facet '{segment.Name}' is not available for '{node.Path}'."), node);
            if (!node.Attributes.IsContainer)
                return NodeResolveResult.Failure(new NodeError(NodeErrorKind.NotFound, $"'{node.Path}' has no children."), node);

            Node? child;
            lock (_lock)
                child = node.IsDetached ? null : node.KnownChildrenBySegment.GetValueOrDefault(segment.Name);

            if (child is null)
            {
                NodeDescriptor? descriptor;
                try
                {
                    var parent = node;
                    descriptor = await Task.Run(() => parent.Owner.DiscoverChildAsync(parent, segment.Name, cancellationToken).AsTask(), cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    return NodeResolveResult.Failure(NodeError.FromException(exception), node);
                }

                if (descriptor is null)
                    return NodeResolveResult.Failure(new NodeError(NodeErrorKind.NotFound, $"'{segment.Name}' does not exist in '{node.Path}'."), node);

                var changes = new NodeChangeCollector();
                lock (_lock)
                    child = GetOrAddChild(node, descriptor, changes);
                changes.Raise();

                if (child is null)
                    return NodeResolveResult.Failure(new NodeError(NodeErrorKind.NotFound, $"'{node.Path}' was removed while resolving '{path}'."), node);
            }
            node = child;
        }
        return NodeResolveResult.Success(node);
    }

    private void ReleaseViewState(Node node, object visitor, NodeViewState state, bool removesChildrenDemand)
    {
        CancellationTokenSource? cancellationToCancel = null;
        lock (_lock)
        {
            node.ViewStates.Remove((visitor, state));
            // A disposed store stopped observing already
            if (removesChildrenDemand && --node.ChildrenDemandCount == 0 && !node.IsDetached && !_isDisposed)
            {
                _logger.LogTrace("Stopped observing {NodePath}", node.Path);
                node.Owner.StopObservingNode(node);
                cancellationToCancel = node.ChildrenDiscoveryCancellation;
            }
        }
        // Cancel outside the lock, as cancellation runs callbacks synchronously
        try
        {
            cancellationToCancel?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The discovery finished meanwhile
        }
    }

    /// <remarks>Must be called under the lock.</remarks>
    private void RequestChildrenDiscovery(Node node, bool isDelayed)
    {
        if (node.IsDetached || _isDisposed)
            return;

        // A discovery is pending or running; run once more afterwards to pick up the latest state
        if (node.ChildrenDiscoveryCancellation is not null)
        {
            node.IsChildrenDiscoveryRequestedAgain = true;
            return;
        }

        var cancellation = new CancellationTokenSource();
        node.ChildrenDiscoveryCancellation = cancellation;
        _ = RunChildrenDiscoveryAsync(node, isDelayed, cancellation);
    }

    private async Task RunChildrenDiscoveryAsync(Node node, bool isDelayed, CancellationTokenSource cancellation)
    {
        var cancellationToken = cancellation.Token;
        var changes = new NodeChangeCollector();
        try
        {
            // Leave the caller's lock before doing anything
            if (isDelayed)
                await Task.Delay(_invalidationDelay, cancellationToken);
            else
                await Task.Yield();

            lock (_lock)
            {
                node.IsDiscoveringChildren = true;
                changes.Add(node, NodeChangeKinds.DiscoveryState);
            }
            changes.Raise();

            _logger.LogDebug("Discovering the children of {NodePath}", node.Path);
            var descriptors = await Task.Run(() => node.Owner.DiscoverChildrenAsync(node, cancellationToken).AsTask(), cancellationToken);
            lock (_lock)
            {
                if (!cancellationToken.IsCancellationRequested && !node.IsDetached && !_isDisposed)
                {
                    MergeChildren(node, descriptors, changes);
                    _logger.LogDebug("Discovered {ChildCount} children of {NodePath}", node.Children.Count, node.Path);
                    node.ChildrenState = NodeChildrenState.Discovered;
                    node.ChildrenError = null;
                    changes.Add(node, NodeChangeKinds.DiscoveryState);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Nobody needs the children anymore
            _logger.LogTrace("Cancelled the discovery of the children of {NodePath}", node.Path);
        }
        catch (Exception exception)
        {
            // Usually expected, eg. an inaccessible folder, which the GUI shows as error page
            _logger.LogWarning("Could not discover the children of {NodePath}: {ErrorMessage}", node.Path, exception.Message);
            _logger.LogDebug(exception, "Discovery of the children of {NodePath} failed", node.Path);
            lock (_lock)
            {
                if (!node.IsDetached)
                {
                    node.ChildrenState = NodeChildrenState.Failed;
                    node.ChildrenError = NodeError.FromException(exception);
                    node.Children = [];
                    changes.Add(node, NodeChangeKinds.Children | NodeChangeKinds.DiscoveryState);
                }
            }
        }
        finally
        {
            lock (_lock)
            {
                if (node.ChildrenDiscoveryCancellation == cancellation)
                {
                    node.ChildrenDiscoveryCancellation = null;
                    if (node.IsDiscoveringChildren)
                    {
                        node.IsDiscoveringChildren = false;
                        changes.Add(node, NodeChangeKinds.DiscoveryState);
                    }

                    var isRequestedAgain = node.IsChildrenDiscoveryRequestedAgain;
                    node.IsChildrenDiscoveryRequestedAgain = false;
                    if (isRequestedAgain && node.ChildrenDemandCount > 0)
                        RequestChildrenDiscovery(node, isDelayed: true);
                }
            }
            cancellation.Dispose();
        }
        changes.Raise();
    }

    /// <remarks>Must be called under the lock.</remarks>
    private void MergeChildren(Node parent, IReadOnlyList<NodeDescriptor> descriptors, NodeChangeCollector changes)
    {
        var children = new List<Node>(descriptors.Count);
        var listedSegments = new HashSet<string>(StringComparer.Ordinal);
        foreach (var descriptor in descriptors)
        {
            if (!listedSegments.Add(descriptor.Segment))
                continue; // Duplicate reported by the provider
            if (GetOrAddChild(parent, descriptor, changes) is { } child)
                children.Add(child);
        }

        // Known but no longer listed, includes children that were only resolved but never listed before
        foreach (var knownChild in parent.KnownChildrenBySegment.Values.ToList())
        {
            if (!listedSegments.Contains(knownChild.Path.LastSegment!.Value.Name))
                Detach(knownChild, changes);
        }

        if (!children.SequenceEqual(parent.Children))
        {
            parent.Children = children;
            changes.Add(parent, NodeChangeKinds.Children);
        }
    }

    /// <remarks>Must be called under the lock.</remarks>
    private Node? GetOrAddChild(Node parent, NodeDescriptor descriptor, NodeChangeCollector changes)
    {
        if (parent.IsDetached)
            return null;

        if (parent.KnownChildrenBySegment.TryGetValue(descriptor.Segment, out var existingChild))
        {
            if (existingChild.Attributes != descriptor.Attributes)
            {
                existingChild.Attributes = descriptor.Attributes;
                changes.Add(existingChild, NodeChangeKinds.Attributes);
            }
            return existingChild;
        }

        // TODO Let other contributors add children once discovery components exist; for now the parent's owner owns all its children
        var child = new Node(parent.Path.Append(descriptor.Segment), parent, parent.Owner, descriptor.Attributes);
        parent.KnownChildrenBySegment.Add(descriptor.Segment, child);
        _nodesById.Add(child.Id, child);
        _nodesByPath[child.Path] = child;
        return child;
    }

    /// <summary>
    /// Moves <paramref name="node"/> and its known subtree to <paramref name="newPath"/>.
    /// </summary>
    /// <remarks>Must be called under the lock.</remarks>
    private void Rekey(Node node, NodePath newPath, NodeChangeCollector changes)
    {
        if (_nodesByPath.GetValueOrDefault(node.Path) == node)
            _nodesByPath.Remove(node.Path);
        node.Path = newPath;
        _nodesByPath[newPath] = node;
        changes.Add(node, NodeChangeKinds.Path);

        if (node.ChildrenDemandCount > 0)
        {
            // Owners may observe by path, eg. a file system watcher on the old folder
            node.Owner.StopObservingNode(node);
            node.Owner.StartObservingNode(node, this);
            // A running discovery may still list the old path
            RequestChildrenDiscovery(node, isDelayed: true);
        }

        foreach (var (segment, child) in node.KnownChildrenBySegment)
            Rekey(child, newPath.Append(segment), changes);
    }

    /// <remarks>Must be called under the lock.</remarks>
    private void Detach(Node node, NodeChangeCollector changes)
    {
        foreach (var knownChild in node.KnownChildrenBySegment.Values.ToList())
            Detach(knownChild, changes);

        node.IsDetached = true;
        _logger.LogDebug("Detached {NodePath}", node.Path);
        node.KnownChildrenBySegment.Clear();
        node.Parent?.KnownChildrenBySegment.Remove(node.Path.LastSegment!.Value.Name);
        _nodesById.Remove(node.Id);
        _nodesByPath.Remove(node.Path);
        if (node.ChildrenDemandCount > 0)
            node.Owner.StopObservingNode(node);
        if (node.ChildrenDiscoveryCancellation is { } cancellation)
            changes.AddCancellation(cancellation);
        changes.Add(node, NodeChangeKinds.Detached);
    }

    /// <summary>
    /// Collects node changes and cancellations under the lock, to apply them afterwards outside of it.
    /// </summary>
    /// <remarks>
    /// Cancelling runs continuations synchronously, which could re-enter the lock on the same thread in the middle of a mutation.
    /// </remarks>
    private sealed class NodeChangeCollector
    {
        public void Add(Node node, NodeChangeKinds kinds)
        {
            _kindsByNode[node] = _kindsByNode.GetValueOrDefault(node) | kinds;
        }

        public void AddCancellation(CancellationTokenSource cancellation)
        {
            _cancellations.Add(cancellation);
        }

        public void Raise()
        {
            var cancellations = _cancellations.ToList();
            _cancellations.Clear();
            foreach (var cancellation in cancellations)
            {
                try
                {
                    cancellation.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // The discovery finished meanwhile
                }
            }

            var changes = _kindsByNode.ToList();
            _kindsByNode.Clear();
            foreach (var (node, kinds) in changes)
                node.RaiseChanged(kinds);
        }

        private readonly Dictionary<Node, NodeChangeKinds> _kindsByNode = [];
        private readonly List<CancellationTokenSource> _cancellations = [];
    }

    private sealed class ViewStateLease(NodeStore store, Node node, object visitor, NodeViewState state, bool removesChildrenDemand) : IDisposable
    {
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
                store.ReleaseViewState(node, visitor, state, removesChildrenDemand);
        }

        private int _isDisposed;
    }

    private sealed class DetachedLease : IDisposable
    {
        public void Dispose()
        {
            // Nothing was registered for a detached node
        }
    }

    private readonly ILogger<NodeStore> _logger;
    private readonly Lock _lock = new();
    private readonly TimeSpan _invalidationDelay;
    private readonly Dictionary<Guid, Node> _nodesById = [];
    private readonly Dictionary<NodePath, Node> _nodesByPath = [];
    private bool _isDisposed;

    private static readonly DetachedLease _detachedLease = new();
}
