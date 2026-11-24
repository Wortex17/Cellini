using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Actions;

/// <summary>
/// Resolver collecting the actions of all its <see cref="INodeActionProvider"/>s.
/// Caches the last results, so a selection that is asked for repeatedly, eg. by the status bar and then a context menu, resolves once.
/// </summary>
/// <remarks>
/// A cached result is used while the nodes keep their paths and attributes, the context is the same and the result is younger than <see cref="CacheLifetime"/>.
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

    public async ValueTask<IReadOnlyList<NodeAction>> GetActionsAsync(IReadOnlyList<Node> nodes, NodeActionContext context, CancellationToken cancellationToken = default)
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
        IReadOnlyList<NodeAction> sortedActions = [.. actions.OrderBy(action => action.Order)];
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

    /// <summary>
    /// Identifies a resolution: the same nodes in the same order, with the same paths and attributes, in the same context
    /// </summary>
    /// <remarks>Attributes are replaced as a whole on change, so comparing them by reference finds every change.</remarks>
    private sealed class CacheKey : IEquatable<CacheKey>
    {
        public CacheKey(IReadOnlyList<Node> nodes, NodeActionContext context)
        {
            _context = context;
            _nodes = [.. nodes.Select(node => (node, node.Path, node.Attributes))];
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
                var (node, path, attributes) = _nodes[index];
                var (otherNode, otherPath, otherAttributes) = other._nodes[index];
                if (node != otherNode || !ReferenceEquals(attributes, otherAttributes) || path != otherPath)
                    return false;
            }
            return true;
        }

        public override bool Equals(object? obj) => obj is CacheKey other && Equals(other);

        public override int GetHashCode() => _hashCode;

        private readonly NodeActionContext _context;
        private readonly (Node Node, NodePath Path, NodeAttributes Attributes)[] _nodes;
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
