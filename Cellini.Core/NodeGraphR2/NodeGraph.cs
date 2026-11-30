using System.Collections.Concurrent;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// The default <see cref="INodeGraph"/>.
/// </summary>
/// <remarks>
/// Node state only changes inside updates of the serial update loop. The index of known nodes may be read from any thread.
/// Node events are collected during an update and raised once it is applied, still on the loop, so handlers see a consistent graph.
/// </remarks>
public sealed class NodeGraph : INodeGraph, IDisposable
{
    public ICNode Root => _root;

    public NodeGraph(IFacetProviderLocator providerLocator, IVirtualFileSystem vfs, ILogger<NodeGraph> logger)
    {
        _providerLocator = providerLocator;
        _vfs = vfs;
        _logger = logger;
        _root = new CNode(NodePath.Root, parent: null);
        _nodesByPath[_root.Path] = _root;
        _logger.LogDebug("Created the node graph with the Facets {Facets}", providerLocator.Facets);
    }

    public INode? TryGetNode(NodePath path) => _nodesByPath.GetValueOrDefault(path);

    public async Task<MaterializationResult> MaterializeAsync(NodePath path, FacetFilter? filter = null, CancellationToken cancellationToken = default)
    {
        ThrowIfNoNodePath(path);
        filter ??= FacetFilter.Any;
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
            var result = await RunUpdateAsync(() => ApplyFNode(fnodePath, attempt));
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
        var facets = filter.SelectFrom(_providerLocator.Facets).Where(facet => knownCnode?.GetFNode(facet) is null).ToList();
        var attempts = await AttemptAllAsync(path, facets, vfsProbe, cancellationToken);
        return LogResult(path, await RunUpdateAsync(() => ApplyCNode(path, filter, attempts)));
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

    /// <summary>
    /// Stops the update loop and disposes the facet data of all fnodes. Waits for updates already queued.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
            return;

        var disposal = _queue.RunAsync(DisposeNodes);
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
    private MaterializationResult ApplyFNode(NodePath fnodePath, MaterializationAttemptResult attempt)
    {
        var data = attempt.Data!;
        if (_nodesByPath.TryGetValue(fnodePath, out var existing))
        {
            // Another operation materialized it meanwhile
            data.Dispose();
            return MaterializationResult.Success(existing);
        }
        if (EnsureCnode(fnodePath.ToCnodePath()) is not { } subject)
        {
            data.Dispose();
            return MaterializationResult.Failure(CreateParentRemovedError(fnodePath));
        }
        return MaterializationResult.Success(AddFNode(subject, fnodePath.Facet!, data, attempt.Error));
    }

    /// <remarks>Runs in the update loop.</remarks>
    private MaterializationResult ApplyCNode(NodePath cnodePath, FacetFilter filter, IReadOnlyList<(string Facet, MaterializationAttemptResult Result)> attempts)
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
        foreach (var (facet, result) in successes)
        {
            if (cnode.GetFNode(facet) is null)
                AddFNode(cnode, facet, result.Data!, result.Error);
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
    private FNode AddFNode(CNode subject, string facet, IFacetNodeData data, NodeError? error)
    {
        var fnode = new FNode(subject.Path.SwitchContext(facet), subject, data, error);
        _nodesByPath[fnode.Path] = fnode;
        subject.AddFNode(fnode);
        MarkChanged(subject, NodeChangeKinds.FNodes);
        _logger.LogTrace("Created fnode {Path}", fnode.Path);
        return fnode;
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

    private readonly IFacetProviderLocator _providerLocator;
    private readonly IVirtualFileSystem _vfs;
    private readonly ILogger<NodeGraph> _logger;
    private readonly CNode _root;
    private readonly SerialUpdateQueue _queue = new();
    // Written in the update loop only, read from any thread
    private readonly ConcurrentDictionary<NodePath, Node> _nodesByPath = new();
    // Used in the update loop only
    private readonly Dictionary<Node, NodeChangeKinds> _pendingChanges = [];
    private int _isDisposed;
}
