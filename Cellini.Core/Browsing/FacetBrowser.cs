using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Browsing;

public sealed class FacetBrowser : IFacetBrowser
{
    public NodePath? LocationPath { get; private set; }

    public Node? LocationNode { get; private set; }

    public NodeError? LocationError { get; private set; }

    public bool IsResolvingLocation { get; private set; }

    public bool CanGoBack => _backHistory.Count > 0;

    public bool CanGoForward => _forwardHistory.Count > 0;

    public bool CanGoUp => LocationPath?.Parent is not null;

    public event EventHandler? LocationChanged;

    public FacetBrowser(INodeStore store, ILogger<FacetBrowser> logger)
    {
        _store = store;
        _logger = logger;
        _synchronizationContext = SynchronizationContext.Current;
    }

    public Task NavigateAsync(NodePath path)
    {
        _logger.LogDebug("Navigating from {PreviousNodePath} to {NodePath}", LocationPath, path);
        if (LocationPath is not null && LocationPath != path)
        {
            _backHistory.Push(LocationPath);
            _forwardHistory.Clear();
        }
        return ShowAsync(path);
    }

    public Task GoBackAsync(int steps = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(steps, 1);
        if (_backHistory.Count == 0)
            return Task.CompletedTask;
        var path = MoveInHistory(_backHistory, _forwardHistory, steps);
        _logger.LogDebug("Going back {StepCount} entries to {NodePath}", steps, path);
        return ShowAsync(path);
    }

    public Task GoForwardAsync(int steps = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(steps, 1);
        if (_forwardHistory.Count == 0)
            return Task.CompletedTask;
        var path = MoveInHistory(_forwardHistory, _backHistory, steps);
        _logger.LogDebug("Going forward {StepCount} entries to {NodePath}", steps, path);
        return ShowAsync(path);
    }

    public NavigationHistory? CaptureHistory()
    {
        // Enumerating a stack starts at the top, ie. the nearest entry
        return LocationPath is { } location ? new NavigationHistory(_backHistory.ToList(), location, _forwardHistory.ToList()) : null;
    }

    public Task RestoreHistoryAsync(NavigationHistory history)
    {
        _logger.LogDebug("Restoring a history of {BackCount} back and {ForwardCount} forward entries at {NodePath}", history.Back.Count, history.Forward.Count, history.Current);
        RefillHistory(_backHistory, history.Back);
        RefillHistory(_forwardHistory, history.Forward);
        return ShowAsync(history.Current);
    }

    public Task GoUpAsync()
    {
        return LocationPath?.Parent is { } parentPath ? NavigateAsync(parentPath) : Task.CompletedTask;
    }

    public Task RefreshAsync()
    {
        _logger.LogDebug("Refreshing {NodePath}", LocationPath);
        if (LocationNode is { } node)
        {
            _store.InvalidateChildren(node);
            return Task.CompletedTask;
        }
        return LocationPath is { } path ? ShowAsync(path) : Task.CompletedTask;
    }

    public IDisposable AcquireViewState(Node node, NodeViewState state) => _store.AcquireViewState(this, node, state);

    public void Dispose()
    {
        _navigationVersion++;
        SetLocationNode(null);
    }

    private async Task ShowAsync(NodePath path)
    {
        // Only the latest navigation may set the location, earlier ones may still be resolving
        var navigationVersion = ++_navigationVersion;
        LocationPath = path;
        LocationError = null;
        IsResolvingLocation = true;
        SetLocationNode(null);
        LocationChanged?.Invoke(this, EventArgs.Empty);

        NodeResolveResult result;
        try
        {
            result = await _store.ResolveAsync(path);
        }
        catch (Exception exception)
        {
            // Callers usually do not await navigations, so show the failure instead of losing it in a task nobody observes
            _logger.LogError(exception, "Navigating to {NodePath} failed unexpectedly", path);
            result = NodeResolveResult.Failure(NodeError.FromException(exception), null);
        }
        if (navigationVersion != _navigationVersion)
        {
            _logger.LogTrace("Dropping the result for {NodePath}, as a later navigation took over", path);
            return;
        }

        IsResolvingLocation = false;
        if (result.IsSuccess)
        {
            // Show the canonical path, eg. with the actual casing
            LocationPath = result.Node.Path;
            SetLocationNode(result.Node);
            _logger.LogDebug("Showing {NodePath}", LocationPath);
        }
        else
        {
            LocationError = result.Error;
            _logger.LogWarning("Could not navigate to {NodePath}, showing the error: {ErrorKind} {ErrorMessage}", path, result.Error.Kind, result.Error.Message);
        }
        LocationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetLocationNode(Node? node)
    {
        if (LocationNode is { } previousNode)
            previousNode.Changed -= HandleLocationNodeChanged;
        _locationLease?.Dispose();
        _locationLease = null;

        LocationNode = node;
        if (node is null)
            return;
        node.Changed += HandleLocationNodeChanged;
        _locationLease = _store.AcquireViewState(this, node, NodeViewState.Visited);
    }

    private void HandleLocationNodeChanged(object? sender, NodeChangedEventArgs e)
    {
        var node = (Node)sender!;
        if (e.Kinds.HasFlag(NodeChangeKinds.Detached))
        {
            // The location was deleted or moved; resolve its path again, which shows a 404 unless something new is there
            Post(() =>
            {
                if (LocationNode == node && LocationPath is { } path)
                {
                    _logger.LogDebug("The location {NodePath} was detached, resolving it again", path);
                    _ = ShowAsync(path);
                }
            });
        }
        else if (e.Kinds.HasFlag(NodeChangeKinds.Path))
        {
            Post(() =>
            {
                if (LocationNode == node && LocationPath is { } oldPath && oldPath != node.Path)
                    FollowRenamedLocation(oldPath, node.Path);
            });
        }
    }

    /// <summary>
    /// Moves the location and the history entries below the renamed node to their new paths.
    /// </summary>
    private void FollowRenamedLocation(NodePath oldPath, NodePath newPath)
    {
        // A rename keeps the depth, so the renamed node is where the paths first differ: the location itself or one of its ancestors
        var renamedDepth = 0;
        while (renamedDepth < oldPath.Segments.Length && renamedDepth < newPath.Segments.Length && oldPath.Segments[renamedDepth] == newPath.Segments[renamedDepth])
            renamedDepth++;
        var oldRenamedPath = oldPath.Truncate(Math.Min(renamedDepth + 1, oldPath.Segments.Length));
        var newRenamedPath = newPath.Truncate(Math.Min(renamedDepth + 1, newPath.Segments.Length));

        _logger.LogDebug("The location {OldNodePath} was renamed to {NodePath}", oldPath, newPath);
        LocationPath = newPath;
        RebaseHistory(_backHistory, oldRenamedPath, newRenamedPath);
        RebaseHistory(_forwardHistory, oldRenamedPath, newRenamedPath);
        LocationChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void RebaseHistory(Stack<NodePath> history, NodePath oldAncestor, NodePath newAncestor)
    {
        RefillHistory(history, history.Select(path => path.Rebase(oldAncestor, newAncestor)).ToList());
    }

    /// <param name="entries">The new entries, the nearest first</param>
    private static void RefillHistory(Stack<NodePath> history, IReadOnlyList<NodePath> entries)
    {
        // Push the oldest first, so the nearest ends up on top
        history.Clear();
        for (var index = entries.Count - 1; index >= 0; index--)
            history.Push(entries[index]);
    }

    /// <summary>
    /// Pops up to <paramref name="steps"/> entries from <paramref name="from"/>, pushing the location and the skipped entries onto <paramref name="to"/>
    /// </summary>
    /// <returns>The entry to show</returns>
    private NodePath MoveInHistory(Stack<NodePath> from, Stack<NodePath> to, int steps)
    {
        var path = from.Pop();
        if (LocationPath is not null)
            to.Push(LocationPath);
        for (var step = 1; step < steps && from.Count > 0; step++)
        {
            to.Push(path);
            path = from.Pop();
        }
        return path;
    }

    private void Post(Action action)
    {
        if (_synchronizationContext is null)
            action();
        else
            _synchronizationContext.Post(_ => action(), null);
    }

    private readonly INodeStore _store;
    private readonly ILogger<FacetBrowser> _logger;
    private readonly SynchronizationContext? _synchronizationContext;
    private readonly Stack<NodePath> _backHistory = new();
    private readonly Stack<NodePath> _forwardHistory = new();
    private IDisposable? _locationLease;
    private int _navigationVersion;
}
