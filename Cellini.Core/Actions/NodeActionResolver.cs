using Cellini.Core.Graph;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Actions;

/// <summary>
/// Resolver collecting the actions of all its <see cref="INodeActionProvider"/>s.
/// Caches the last results, so a selection that is asked for repeatedly, eg. by the status bar and then a context menu, resolves once.
/// </summary>
/// <remarks>
/// A node gets at most one default action: a default action is kept only if none of its nodes is covered by a default action ordered before it.
/// So Enter on a zip file browses into it, and opening it with its application stays a further action.
/// A cached result is used while the nodes keep their paths and the facet data of their fnodes, the context is the same and the result is younger than <see cref="CacheLifetime"/>.
/// The lifetime covers what the resolver cannot see, eg. the user picking another default application in the system.
/// </remarks>
public sealed class NodeActionResolver : INodeActionResolver
{
    public static TimeSpan CacheLifetime { get; } = TimeSpan.FromSeconds(30);

    /// <param name="providers">Asked in this order; actions of the same <see cref="NodeAction.Order"/> keep it</param>
    /// <param name="timeProvider">Measures the age of cached results; <c>null</c> for the system time</param>
    public NodeActionResolver(IEnumerable<INodeActionProvider> providers, ILogger<NodeActionResolver> logger, TimeProvider? timeProvider = null)
    {
        _providers = [.. providers];
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async ValueTask<IReadOnlyList<NodeAction>> GetActionsAsync(IReadOnlyList<INode> nodes, NodeActionContext context, CancellationToken cancellationToken = default)
    {
        if (nodes.Count == 0)
            return [];

        var key = new CacheKey(nodes, context);
        var now = _timeProvider.GetUtcNow();
        lock (_lock)
        {
            if (_cache.TryGetValue(key, out var cached) && now - cached.ResolvedTime < CacheLifetime)
                return cached.Actions;
        }

        var actions = new List<NodeAction>();
        foreach (var provider in _providers)
        {
            try
            {
                actions.AddRange(await provider.GetActionsAsync(nodes, context, cancellationToken));
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(exception, "The action provider {ActionProviderName} failed for {NodeCount} nodes, going on without its actions", provider.Name, nodes.Count);
            }
        }
        IReadOnlyList<NodeAction> sortedActions = KeepOneDefaultPerNode([.. actions.OrderBy(action => action.Order)]);
        _logger.LogTrace("Resolved {ActionCount} actions for {NodeCount} nodes: {ActionIds}", sortedActions.Count, nodes.Count, sortedActions.Select(action => action.Id));

        lock (_lock)
        {
            if (_cache.Remove(key))
                _cacheOrder.Remove(key);
            _cache.Add(key, (sortedActions, now));
            _cacheOrder.AddLast(key);
            while (_cache.Count > CacheCapacity && _cacheOrder.First is { } oldest)
            {
                _cache.Remove(oldest.Value);
                _cacheOrder.RemoveFirst();
            }
        }
        return sortedActions;
    }

    private IReadOnlyList<NodeAction> KeepOneDefaultPerNode(IReadOnlyList<NodeAction> sortedActions)
    {
        var coveredNodes = new HashSet<INode>(ReferenceEqualityComparer.Instance);
        var result = new List<NodeAction>(sortedActions.Count);
        foreach (var action in sortedActions)
        {
            if (!action.IsDefault)
            {
                result.Add(action);
            }
            else if (action.Nodes.Any(coveredNodes.Contains))
            {
                _logger.LogTrace("{ActionId} is no default action, as an earlier one covers its nodes", action.Id);
                result.Add(action.AsNonDefault());
            }
            else
            {
                coveredNodes.UnionWith(action.Nodes);
                result.Add(action);
            }
        }
        return result;
    }

    /// <summary>
    /// Identifies a resolution: the same nodes in the same order, with the same paths and facet data, in the same context
    /// </summary>
    /// <remarks>Facet data is replaced as a whole on change, so comparing it by reference finds every change.</remarks>
    private sealed class CacheKey : IEquatable<CacheKey>
    {
        public CacheKey(IReadOnlyList<INode> nodes, NodeActionContext context)
        {
            _context = context;
            _nodes = [.. nodes.Select(node => (node, node.Path, GetFacetData(node)))];
            var hash = new HashCode();
            hash.Add(context);
            foreach (var node in nodes)
                hash.Add(node.Id);
            _hashCode = hash.ToHashCode();
        }

        public bool Equals(CacheKey? other)
        {
            if (other is null || other._hashCode != _hashCode || other._context != _context || other._nodes.Length != _nodes.Length)
                return false;
            for (var index = 0; index < _nodes.Length; index++)
            {
                var (node, path, data) = _nodes[index];
                var (otherNode, otherPath, otherData) = other._nodes[index];
                if (node != otherNode || path != otherPath || !data.SequenceEqual(otherData, ReferenceEqualityComparer.Instance))
                    return false;
            }
            return true;
        }

        public override bool Equals(object? obj) => obj is CacheKey other && Equals(other);

        public override int GetHashCode() => _hashCode;

        private static IFacetNodeData[] GetFacetData(INode node)
        {
            return node switch
            {
                ICNode cnode => [.. cnode.FNodes.Select(fnode => fnode.Data)],
                IFNode fnode => [fnode.Data],
                _ => [],
            };
        }

        private readonly NodeActionContext _context;
        private readonly (INode Node, NodePath Path, IFacetNodeData[] Data)[] _nodes;
        private readonly int _hashCode;
    }

    private const int CacheCapacity = 16;

    private readonly IReadOnlyList<INodeActionProvider> _providers;
    private readonly ILogger<NodeActionResolver> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();
    private readonly Dictionary<CacheKey, (IReadOnlyList<NodeAction> Actions, DateTimeOffset ResolvedTime)> _cache = [];
    private readonly LinkedList<CacheKey> _cacheOrder = [];
}
