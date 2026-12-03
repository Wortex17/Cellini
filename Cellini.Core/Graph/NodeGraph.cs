using Cellini.Core.Assets;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Graph;

/// <summary>
/// The default <see cref="INodeGraph"/>.
/// </summary>
/// <remarks>
/// Node state only changes inside updates of the serial update loop. The index of known nodes may be read from any thread.
/// Node events are collected during an update and raised once it is applied, still on the loop, so handlers see a consistent graph.
/// The cleanup runs after every operation, for the nodes it touched, and after a pin is removed, for the node of the pin.
/// It computes the retained nodes from the pins and expansions each time it runs.
/// Expansions are kept in line with the pins after every change to pins or nodes, see NodeGraph.Expansions.cs.
/// </remarks>
public sealed partial class NodeGraph : INodeGraph, IDisposable
{
    public ICNode Root => _root;

    public string RootDisplayName => _canonicalProvider.RootDisplayName;

    public IReadOnlyCollection<string> PrivateTreeFacets => _providerLocator.PrivateTreeFacets;

    public AssetRef? GetFacetIcon(string facet) => _providerLocator.GetFacetIcon(facet);

    public NodeGraph(ICanonicalNodeProvider canonicalProvider, IFacetProviderLocator providerLocator, IVirtualFileSystem vfs, ILogger<NodeGraph> logger, NodeGraphOptions? options = null)
    {
        _options = options ?? NodeGraphOptions.Default;
        ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxConcurrentAttempts, 1, nameof(options));
        _attemptSlots = new SemaphoreSlim(_options.MaxConcurrentAttempts);
        _canonicalProvider = canonicalProvider;
        _providerLocator = providerLocator;
        _vfs = vfs;
        _logger = logger;
        _root = new CNode(NodePath.Root, parent: null);
        _nodesByPath[_root.Path] = _root;
        SubscribeToReporters();
        _logger.LogDebug("Created the node graph with the Facets {Facets}, cleanup {IsCleanupEnabled}", providerLocator.Facets, _options.IsCleanupEnabled);
    }

    public INode? TryGetNode(NodePath path) => _nodesByPath.GetValueOrDefault(path);

    public async Task<MaterializationResult> MaterializeAsync(NodePath path, FacetFilter? filter = null, CancellationToken cancellationToken = default)
    {
        ThrowIfNoNodePath(path);
        var area = new List<Node>();
        try
        {
            return await MaterializeInternalAsync(path, filter ?? FacetFilter.Any, area, cancellationToken);
        }
        finally
        {
            // Also after a failure, as fnodes on the way may have been created. New nodes may let waiting expansions start
            if (area.Count > 0)
                await RunUpdateAsync(() => CleanUp([.. area, .. UpdateExpansions()]));
        }
    }

    public async Task<bool> CanMaterializeAsync(NodePath path, FacetFilter? filter = null, CancellationToken cancellationToken = default)
    {
        ThrowIfNoNodePath(path);
        filter ??= FacetFilter.Any;
        var knownNode = TryGetNode(path);
        if (knownNode is IFNode || knownNode is ICNode { IsVirtual: false })
            return true;

        // Fnodes before the target have to be known, probing through private trees would need to materialize them
        var cnodePath = path.ToCnodePath();
        for (var stepIndex = 0; stepIndex < cnodePath.Steps.Length; stepIndex++)
        {
            var facet = cnodePath.GetContext(stepIndex);
            if (facet != NodePath.NodeContext && !_nodesByPath.ContainsKey(cnodePath.GetSelfOrPrefix(stepIndex + 1)))
                return false;
        }

        using var vfsProbe = _vfs.CreateCachingReader(new VFSReason("probe", path.ToString()));
        var facets = path.Facet is { } targetFacet ? [targetFacet] : filter.SelectFrom(_providerLocator.Facets).ToList();
        foreach (var facet in facets)
        {
            if (_providerLocator.GetProvider(facet) is { } provider && await provider.ProbeAsync(cnodePath, facet, vfsProbe, cancellationToken))
                return true;
        }
        return false;
    }

    public PinHandle Pin(NodePath path, FacetFilter? filter = null, ExpansionQuery? expansion = null)
    {
        ThrowIfNoNodePath(path);
        var pin = new PinHandle(path, filter ?? FacetFilter.None, expansion, RemovePin);
        RunUpdateAndForget(() => AddPin(pin), pin);
        return pin;
    }

    public async Task<PinnedMaterializationResult> PinAndMaterializeAsync(NodePath path, FacetFilter? filter = null, CancellationToken cancellationToken = default)
    {
        filter ??= FacetFilter.Any;
        // Pin first, so the cleanup after materializing keeps the new node
        var pin = Pin(path, filter);
        try
        {
            return new PinnedMaterializationResult(pin, await MaterializeAsync(path, filter, cancellationToken));
        }
        catch
        {
            pin.Dispose();
            throw;
        }
    }

    public Task CleanUpAsync() => RunUpdateAsync(() => CleanUp([.. _nodesByPath.Values]));

    private async Task<MaterializationResult> MaterializeInternalAsync(NodePath path, FacetFilter filter, List<Node> area, CancellationToken cancellationToken)
    {
        using var vfsProbe = _vfs.CreateCachingReader(new VFSReason("materialize", path.ToString()));

        // Every fnode on the path first, up to and including an fnode target
        for (var stepIndex = 0; stepIndex < path.Steps.Length; stepIndex++)
        {
            var facet = path.GetContext(stepIndex);
            if (facet == NodePath.NodeContext)
                continue;
            var fnodePath = path.GetSelfOrPrefix(stepIndex + 1);
            if (_nodesByPath.ContainsKey(fnodePath))
                continue;

            var attempt = await AttemptAsync(fnodePath.ToCnodePath(), facet, vfsProbe, cancellationToken);
            if (attempt.Data is null)
                return LogResult(path, MaterializationResult.Failure(attempt.Error ?? CreateNoFacetError(fnodePath.ToCnodePath(), FacetFilter.Of(facet))));
            var result = await RunUpdateAsync(() => ApplyFNode(fnodePath, attempt, area));
            if (!result.IsSuccess)
                return LogResult(path, result);
        }

        if (!path.IsCnodePath)
        {
            return LogResult(path, TryGetNode(path) is { } fnode
                ? MaterializationResult.Success(fnode)
                : MaterializationResult.Failure(new NodeError(NodeErrorKind.NotFound, $"'{path}' was removed while it was materialized.")));
        }

        // The target cnode, with the Facets of the filter it does not have yet
        var knownCnode = TryGetNode(path) as ICNode;
        var allFacets = filter.SelectFrom(_providerLocator.Facets).ToList();
        var facets = allFacets.Where(facet => knownCnode?.GetFNode(facet) is null).ToList();
        var attempts = await AttemptAllAsync(path, facets, vfsProbe, cancellationToken);
        var cnodeResult = await RunUpdateAsync(() => ApplyCNode(path, filter, attempts, area));
        if (!cnodeResult.IsSuccess && facets.Count < allFacets.Count && TryGetNode(path) is null)
        {
            // The known cnode was discarded before the result was applied, eg. by a cleanup, so the Facets it had are attempted as well
            _logger.LogDebug("{Path} was discarded while it was materialized, attempting all Facets again", path);
            attempts = await AttemptAllAsync(path, allFacets, vfsProbe, cancellationToken);
            cnodeResult = await RunUpdateAsync(() => ApplyCNode(path, filter, attempts, area));
        }
        return LogResult(path, cnodeResult);
    }

    /// <summary>
    /// Stops the update loop and disposes the facet data of all fnodes. Waits for updates already queued.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
            return;
        UnsubscribeFromReporters();

        var disposal = _queue.RunAsync(() =>
        {
            CancelAllListings();
            DisposeNodes();
        });
        _queue.Dispose();
        // Waiting from inside an update would wait for itself
        if (!SerialUpdateQueue.IsInUpdate)
            disposal.GetAwaiter().GetResult();
        _logger.LogDebug("Disposed the node graph");
    }

    private static void ThrowIfNoNodePath(NodePath path)
    {
        if (path.Scheme != NodePath.NodeScheme)
            throw new ArgumentException($"'{path}' is no '{NodePath.NodeScheme}://' path. Sugar schemes cannot be converted yet.", nameof(path));
    }

    private static NodeError CreateNoFacetError(NodePath cnodePath, FacetFilter filter)
    {
        return new NodeError(NodeErrorKind.NotFound, $"No provider gives a Facet in {filter} for '{cnodePath}'.");
    }

    private MaterializationResult LogResult(NodePath path, MaterializationResult result)
    {
        if (result.IsSuccess)
            _logger.LogDebug("Materialized {Path}", path);
        else
            _logger.LogDebug("Could not materialize {Path}: {ErrorKind} {ErrorMessage}", path, result.Error.Kind, result.Error.Message);
        return result;
    }

    /// <summary>
    /// Runs one materialization attempt outside the update loop. Exceptions of the provider become failures.
    /// </summary>
    private async Task<MaterializationAttemptResult> AttemptAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        if (_providerLocator.GetProvider(facet) is not { } provider)
        {
            _logger.LogDebug("No provider for the Facet {Facet}, so {Path} cannot get it", facet, cnodePath);
            return MaterializationAttemptResult.None;
        }

        await _attemptSlots.WaitAsync(cancellationToken);
        try
        {
            var result = await provider.AttemptMaterializationAsync(cnodePath, facet, vfsProbe, cancellationToken);
            _logger.LogTrace("Attempted {Facet} on {Path}: {HasData}, {Error}", facet, cnodePath, result.Data is not null, result.Error);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "The provider of {Facet} failed to attempt {Path}", facet, cnodePath);
            return MaterializationAttemptResult.Failure(NodeError.FromException(exception));
        }
        finally
        {
            _attemptSlots.Release();
        }
    }

    /// <summary>
    /// Runs the attempts for several Facets at once. If any is cancelled, the data the others gave is disposed.
    /// </summary>
    private async Task<IReadOnlyList<(string Facet, MaterializationAttemptResult Result)>> AttemptAllAsync(NodePath cnodePath, IReadOnlyList<string> facets, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        var attempts = facets.Select(facet => AttemptAsync(cnodePath, facet, vfsProbe, cancellationToken)).ToList();
        try
        {
            await Task.WhenAll(attempts);
        }
        catch
        {
            foreach (var attempt in attempts)
            {
                if (attempt.IsCompletedSuccessfully)
                    attempt.Result.Data?.Dispose();
            }
            throw;
        }
        return [.. facets.Zip(attempts, (facet, attempt) => (facet, attempt.Result))];
    }

    /// <summary>
    /// Runs <paramref name="update"/> in the update loop, then raises the node events it collected.
    /// </summary>
    private Task<T> RunUpdateAsync<T>(Func<T> update)
    {
        return _queue.RunAsync(() =>
        {
            try
            {
                return update();
            }
            finally
            {
                RaisePendingChanges();
            }
        });
    }

    /// <remarks>Runs in the update loop.</remarks>
    private MaterializationResult ApplyFNode(NodePath fnodePath, MaterializationAttemptResult attempt, List<Node> area)
    {
        var data = attempt.Data!;
        if (_nodesByPath.TryGetValue(fnodePath, out var existing))
        {
            // Another operation materialized it meanwhile
            data.Dispose();
            area.Add(existing);
            return MaterializationResult.Success(existing);
        }
        if (EnsureCnode(fnodePath.ToCnodePath()) is not { } subject)
        {
            data.Dispose();
            return MaterializationResult.Failure(CreateParentRemovedError(fnodePath));
        }
        var fnode = AddFNode(subject, fnodePath.Facet!, data, attempt.Error, attempt.References);
        area.Add(fnode);
        return MaterializationResult.Success(fnode);
    }

    /// <remarks>Runs in the update loop.</remarks>
    private MaterializationResult ApplyCNode(NodePath cnodePath, FacetFilter filter, IReadOnlyList<(string Facet, MaterializationAttemptResult Result)> attempts, List<Node> area)
    {
        var successes = attempts.Where(attempt => attempt.Result.Data is not null).ToList();
        if (successes.Count == 0)
        {
            var known = TryGetNode(cnodePath) as ICNode;
            // Filter "none" asks for the cnode alone, so a known one will do
            if (known is not null && (!known.IsVirtual || filter.IsNone))
                return MaterializationResult.Success(known);
            var error = attempts.Select(attempt => attempt.Result.Error).FirstOrDefault(error => error is not null);
            return MaterializationResult.Failure(error ?? CreateNoFacetError(cnodePath, filter));
        }

        if (EnsureCnode(cnodePath) is not { } cnode)
        {
            foreach (var success in successes)
                success.Result.Data!.Dispose();
            return MaterializationResult.Failure(CreateParentRemovedError(cnodePath));
        }
        area.Add(cnode);
        foreach (var (facet, result) in successes)
        {
            if (cnode.GetFNode(facet) is null)
                area.Add(AddFNode(cnode, facet, result.Data!, result.Error, result.References));
            else
                result.Data!.Dispose(); // Another operation materialized it meanwhile
        }
        return MaterializationResult.Success(cnode);
    }

    private static NodeError CreateParentRemovedError(NodePath path)
    {
        return new NodeError(NodeErrorKind.NotFound, $"An fnode on the way to '{path}' was removed while it was materialized.");
    }

    /// <summary>
    /// Finds the cnode at <paramref name="cnodePath"/>, or builds out the chain to it: known parents are used, missing parent cnodes are created as virtual cnodes.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    /// <returns>The cnode, or <c>null</c> if a parent fnode on the way is not known, as fnodes are never created implicitly.</returns>
    private CNode? EnsureCnode(NodePath cnodePath)
    {
        if (_nodesByPath.TryGetValue(cnodePath, out var known))
            return (CNode)known;

        INode? parent = null;
        if (cnodePath.Up() is { } parentPath)
        {
            parent = parentPath.IsCnodePath ? EnsureCnode(parentPath) : TryGetNode(parentPath);
            if (parent is null)
                return null;
        }

        var cnode = new CNode(cnodePath, parent);
        _nodesByPath[cnodePath] = cnode;
        switch (parent)
        {
            case CNode parentCnode:
                parentCnode.AddChild(cnode);
                MarkChanged(parentCnode, NodeChangeKinds.Children);
                break;
            case FNode parentFnode:
                parentFnode.AddChild(cnode);
                MarkChanged(parentFnode, NodeChangeKinds.Children);
                break;
            default:
                _logger.LogDebug("Created the root {Path}", cnodePath); // A root of another authority, eg. a network host
                break;
        }
        _logger.LogTrace("Created cnode {Path}", cnodePath);
        return cnode;
    }

    /// <remarks>Runs in the update loop.</remarks>
    private FNode AddFNode(CNode subject, string facet, IFacetNodeData data, NodeError? error, ImmutableArray<NodeReference> references)
    {
        var fnode = new FNode(subject.Path.SwitchContext(facet), subject, data, error, references);
        _nodesByPath[fnode.Path] = fnode;
        IndexReferences(fnode);
        subject.AddFNode(fnode);
        MarkChanged(subject, NodeChangeKinds.FNodes);
        _logger.LogTrace("Created fnode {Path}", fnode.Path);
        return fnode;
    }

    /// <summary>
    /// Queues an update nobody waits for, eg. for pins. Failures are logged.
    /// </summary>
    private void RunUpdateAndForget(Func<bool> update, PinHandle pin)
    {
        try
        {
            RunUpdateAsync(update).ContinueWith(
                task => _logger.LogError(task.Exception, "Updating the graph for {Pin} failed", pin),
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }
        catch (ObjectDisposedException)
        {
            // The graph is disposed, so there are no pins to update anymore
        }
    }

    /// <remarks>Runs in the update loop.</remarks>
    private bool AddPin(PinHandle pin)
    {
        if (!_pinsByPath.TryGetValue(pin.Path, out var pins))
            _pinsByPath[pin.Path] = pins = [];
        pins.Add(pin);
        _logger.LogDebug("Pinned {Path} with {Filter}, expanding {Expansion}", pin.Path, pin.Filter, pin.Expansion);
        // A changed merged query lists again. Stopping is not possible here, as a pin was only added
        UpdateExpansions();
        return true;
    }

    private void RemovePin(PinHandle pin) => RunUpdateAndForget(() => RemovePinInternal(pin), pin);

    /// <remarks>Runs in the update loop.</remarks>
    private bool RemovePinInternal(PinHandle pin)
    {
        if (_pinsByPath.TryGetValue(pin.Path, out var pins) && pins.Remove(pin) && pins.Count == 0)
            _pinsByPath.Remove(pin.Path);
        _logger.LogDebug("Unpinned {Path}", pin.Path);

        // The area of the pin: its node, for a cnode the fnodes its filter retained, and the children of a stopped expansion
        var area = UpdateExpansions();
        if (_nodesByPath.TryGetValue(pin.Path, out var node))
        {
            area.Add(node);
            if (node is CNode cnode)
                area.AddRange(cnode.FNodes.Cast<Node>());
        }
        return CleanUp(area);
    }

    /// <summary>
    /// Collects the retained nodes: pinned nodes, the fnodes of pinned cnodes in their merged filters, the children of expansions,
    /// and the parent chains of all of these.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    private HashSet<Node> CollectRetained()
    {
        var retained = new HashSet<Node>();
        foreach (var (path, pins) in _pinsByPath)
        {
            if (!_nodesByPath.TryGetValue(path, out var node))
                continue; // Waits for its node
            RetainWithChain(retained, node);
            if (node is CNode cnode)
            {
                var filter = pins.Aggregate(FacetFilter.None, (merged, pin) => merged.Union(pin.Filter));
                foreach (var fnode in cnode.FNodes)
                {
                    if (filter.Contains(fnode.Facet))
                        RetainWithChain(retained, (Node)fnode);
                }
            }
        }
        RetainExpansionChildren(retained);
        RetainReferenceTargets(retained);
        return retained;
    }

    /// <summary>
    /// Retains <paramref name="node"/> and everything it retains in turn: the subject of an fnode, the parent of a cnode, up to the root.
    /// </summary>
    private static void RetainWithChain(HashSet<Node> retained, Node? node)
    {
        // Stops at nodes already retained, as their chains are, too
        while (node is not null && retained.Add(node))
            node = node is FNode fnode ? (Node)fnode.Subject : ((CNode)node).Parent as Node;
    }

    /// <summary>
    /// Discards the nodes of <paramref name="area"/> that may not stay, and cascades to their parents and subjects, also beyond the area.
    /// </summary>
    /// <remarks>Runs in the update loop. Does nothing if the cleanup is disabled.</remarks>
    private bool CleanUp(IEnumerable<Node> area)
    {
        if (!_options.IsCleanupEnabled)
            return false;

        var retained = CollectRetained();
        var candidates = new Queue<Node>(area);
        var discardedCount = 0;
        while (candidates.TryDequeue(out var node))
        {
            if (node.IsDetached || retained.Contains(node) || !MayNotStay(node))
                continue;
            if (Discard(node) is { } next)
                candidates.Enqueue(next);
            // The targets of its active references are no longer retained by it
            if (node is FNode discardedFnode)
            {
                foreach (var target in GetActiveTargetNodes(discardedFnode))
                    candidates.Enqueue(target);
            }
            discardedCount++;
        }
        if (discardedCount > 0)
            _logger.LogDebug("Cleanup discarded {Count} nodes", discardedCount);
        return true;
    }

    /// <returns>Whether the cleanup discards <paramref name="node"/> unless it is retained: a virtual cnode or an fnode, without child cnodes. Never a root.</returns>
    private static bool MayNotStay(Node node) => node switch
    {
        CNode cnode => cnode.Parent is not null && cnode.IsVirtual && cnode.Children.Count == 0,
        FNode fnode => fnode.Children.Count == 0,
        _ => false,
    };

    /// <summary>
    /// Removes <paramref name="node"/> from the graph, detaches it and disposes its facet data.
    /// </summary>
    /// <remarks>Runs in the update loop. The node has no children, see <see cref="MayNotStay"/>.</remarks>
    /// <returns>The node it hung off, ie. the parent of a cnode or the subject of an fnode, to check next.</returns>
    private Node? Discard(Node node)
    {
        _nodesByPath.TryRemove(node.Path, out _);
        node.MarkDetached();
        MarkChanged(node, NodeChangeKinds.Detached);
        _logger.LogTrace("Discarded {Path}", node.Path);
        switch (node)
        {
            case FNode fnode:
                UnindexReferences(fnode);
                var subject = (CNode)fnode.Subject;
                subject.RemoveFNode(fnode);
                MarkChanged(subject, NodeChangeKinds.FNodes);
                fnode.Data.Dispose();
                return subject;
            case CNode { Parent: CNode parentCnode } cnode:
                parentCnode.RemoveChild(cnode);
                MarkChanged(parentCnode, NodeChangeKinds.Children);
                return parentCnode;
            case CNode { Parent: FNode parentFnode } cnode:
                parentFnode.RemoveChild(cnode);
                MarkChanged(parentFnode, NodeChangeKinds.Children);
                return parentFnode;
            default:
                return null;
        }
    }

    /// <remarks>Runs in the update loop.</remarks>
    private void MarkChanged(Node node, NodeChangeKinds kinds)
    {
        _pendingChanges[node] = _pendingChanges.GetValueOrDefault(node) | kinds;
    }

    /// <remarks>Runs in the update loop. A throwing handler is logged and does not stop the others.</remarks>
    private void RaisePendingChanges()
    {
        if (_pendingChanges.Count == 0)
            return;
        var changes = _pendingChanges.ToList();
        _pendingChanges.Clear();
        foreach (var (node, kinds) in changes)
        {
            try
            {
                node.RaiseChanged(kinds);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "A handler of {Path} failed for {ChangeKinds}", node.Path, kinds);
            }
        }
    }

    /// <remarks>Runs in the update loop, as the last update.</remarks>
    private void DisposeNodes()
    {
        foreach (var node in _nodesByPath.Values)
        {
            node.MarkDetached();
            if (node is FNode fnode)
                fnode.Data.Dispose();
        }
        _nodesByPath.Clear();
        _pendingChanges.Clear();
    }

    private readonly NodeGraphOptions _options;
    private readonly ICanonicalNodeProvider _canonicalProvider;
    private readonly IFacetProviderLocator _providerLocator;
    private readonly IVirtualFileSystem _vfs;
    private readonly ILogger<NodeGraph> _logger;
    private readonly CNode _root;
    private readonly SerialUpdateQueue _queue = new();
    // Written in the update loop only, read from any thread
    private readonly ConcurrentDictionary<NodePath, Node> _nodesByPath = new();
    // Used in the update loop only
    private readonly Dictionary<Node, NodeChangeKinds> _pendingChanges = [];
    // Used in the update loop only
    private readonly Dictionary<NodePath, List<PinHandle>> _pinsByPath = [];
    // Used in the update loop only
    private readonly Dictionary<NodePath, ExpansionState> _expansionsByPath = [];
    // Used in the update loop only
    private readonly Dictionary<NodePath, HashSet<FNode>> _referencesByTarget = [];
    private readonly SemaphoreSlim _changesetLock = new(1, 1);
    private readonly SemaphoreSlim _attemptSlots;
    private readonly List<INodeChangeReporter> _reporters = [];
    private int _isDisposed;
}
