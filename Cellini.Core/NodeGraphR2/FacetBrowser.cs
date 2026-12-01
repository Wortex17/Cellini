using Microsoft.Extensions.Logging;

namespace Cellini.Core.NodeGraphR2;

/// <remarks>
/// The location is pinned with the location filter given on creation, and materialized with it.
/// The root <c>node:///</c> is always known and shown as it is, also while virtual.
/// A location that fails is not kept pinned.
/// </remarks>
public sealed class FacetBrowser : INodeGraphBrowser
{
    public INodeGraph Graph { get; }

    public NodePath? LocationPath { get; private set; }

    public INode? LocationNode { get; private set; }

    public NodeError? LocationError { get; private set; }

    public bool IsMaterializingLocation { get; private set; }

    public bool CanGoBack => _backHistory.Count > 0;

    public bool CanGoForward => _forwardHistory.Count > 0;

    public bool CanGoUp => LocationPath?.Up() is not null;

    public event EventHandler? LocationChanged;

    /// <param name="locationFilter">The Facets the location is pinned and materialized with, <see cref="FacetFilter.Any"/> if <c>null</c>.</param>
    public FacetBrowser(INodeGraph graph, ILogger<FacetBrowser> logger, FacetFilter? locationFilter = null)
    {
        Graph = graph;
        _logger = logger;
        _locationFilter = locationFilter ?? FacetFilter.Any;
        _synchronizationContext = SynchronizationContext.Current;
        Graph.ChangesetApplied += HandleChangesetApplied;
    }

    public Task NavigateAsync(NodePath path)
    {
        ThrowIfNoNodePath(path);
        _logger.LogDebug("Navigating from {PreviousPath} to {Path}", LocationPath, path);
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
        _logger.LogDebug("Going back {StepCount} entries to {Path}", steps, path);
        return ShowAsync(path);
    }

    public Task GoForwardAsync(int steps = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(steps, 1);
        if (_forwardHistory.Count == 0)
            return Task.CompletedTask;
        var path = MoveInHistory(_forwardHistory, _backHistory, steps);
        _logger.LogDebug("Going forward {StepCount} entries to {Path}", steps, path);
        return ShowAsync(path);
    }

    public NavigationHistory? CaptureHistory()
    {
        // Enumerating a stack starts at the top, ie. the nearest entry
        return LocationPath is { } location ? new NavigationHistory([.. _backHistory], location, [.. _forwardHistory]) : null;
    }

    public Task RestoreHistoryAsync(NavigationHistory history)
    {
        foreach (var path in history.Back.Append(history.Current).Concat(history.Forward))
            ThrowIfNoNodePath(path);
        _logger.LogDebug("Restoring a history of {BackCount} back and {ForwardCount} forward entries at {Path}", history.Back.Count, history.Forward.Count, history.Current);
        RefillHistory(_backHistory, history.Back);
        RefillHistory(_forwardHistory, history.Forward);
        return ShowAsync(history.Current);
    }

    public Task GoUpAsync()
    {
        return LocationPath?.Up() is { } parentPath ? NavigateAsync(parentPath) : Task.CompletedTask;
    }

    public Task RefreshAsync()
    {
        _logger.LogDebug("Refreshing {Path}", LocationPath);
        if (LocationNode is { IsDetached: false } node)
            return Graph.RefreshAsync(node.Path);
        return LocationPath is { } path ? ShowAsync(path) : Task.CompletedTask;
    }

    public void Dispose()
    {
        _navigationVersion++;
        Graph.ChangesetApplied -= HandleChangesetApplied;
        SetLocation(null, null);
    }

    private async Task ShowAsync(NodePath path)
    {
        // Only the latest navigation may set the location, earlier ones may still be materializing
        var navigationVersion = ++_navigationVersion;
        LocationPath = path;
        LocationError = null;
        IsMaterializingLocation = true;
        var previousPin = _locationPin;
        _locationPin = null;
        SetLocation(null, null);

        PinHandle? pin = null;
        MaterializationResult result;
        try
        {
            // Pins the new location before anything is released, so a cleanup caused by the release or by handlers of LocationChanged,
            // eg. a widget dropping the expansion of the previous location, keeps the new location
            Task<PinnedMaterializationResult> materializing;
            if (path == Graph.Root.Path)
            {
                // The root is always known, also while virtual, so it cannot fail like other virtual cnodes
                materializing = Task.FromResult(new PinnedMaterializationResult(Graph.Pin(path, _locationFilter), MaterializationResult.Success(Graph.Root)));
            }
            else
            {
                materializing = Graph.PinAndMaterializeAsync(path, _locationFilter);
            }
            previousPin?.Dispose();
            LocationChanged?.Invoke(this, EventArgs.Empty);
            (pin, result) = await materializing;
        }
        catch (Exception exception)
        {
            previousPin?.Dispose();
            // Callers usually do not await navigations, so show the failure instead of losing it in a task nobody observes
            _logger.LogError(exception, "Navigating to {Path} failed unexpectedly", path);
            result = MaterializationResult.Failure(NodeError.FromException(exception));
        }
        if (navigationVersion != _navigationVersion)
        {
            _logger.LogTrace("Dropping the result for {Path}, as a later navigation took over", path);
            pin?.Dispose();
            return;
        }

        IsMaterializingLocation = false;
        if (result.IsSuccess)
        {
            SetLocation(result.Node, pin);
            _logger.LogDebug("Showing {Path}", path);
        }
        else
        {
            pin?.Dispose();
            LocationError = result.Error;
            _logger.LogWarning("Could not navigate to {Path}, showing the error: {ErrorKind} {ErrorMessage}", path, result.Error.Kind, result.Error.Message);
        }
        LocationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetLocation(INode? node, PinHandle? pin)
    {
        if (LocationNode is { } previousNode)
            previousNode.Changed -= HandleLocationNodeChanged;
        _locationPin?.Dispose();

        LocationNode = node;
        _locationPin = pin;
        if (node is not null)
            node.Changed += HandleLocationNodeChanged;
    }

    /// <remarks>Raised from the graph's update loop.</remarks>
    private void HandleLocationNodeChanged(object? sender, NodeChangedEventArgs e)
    {
        var node = (INode)sender!;
        // A detached location was deleted or moved away. A cnode that lost its fnodes no longer exists as what it was, unless it is the root.
        // Both materialize their path again, which shows a 404 unless something new is there. A rename then moves the location on.
        var isGone = e.Kinds.HasFlag(NodeChangeKinds.Detached)
            || (e.Kinds.HasFlag(NodeChangeKinds.FNodes) && node is ICNode { IsVirtual: true } && node != Graph.Root);
        if (!isGone)
            return;
        Post(() =>
        {
            if (LocationNode == node && LocationPath is { } path)
            {
                _logger.LogDebug("The location {Path} is gone, materializing it again", path);
                _ = ShowAsync(path);
            }
        });
    }

    /// <remarks>Raised from the graph's update loop.</remarks>
    private void HandleChangesetApplied(object? sender, NodeChangesetEventArgs e)
    {
        if (e.Changeset.Renamed.IsEmpty)
            return;
        Post(() =>
        {
            foreach (var rename in e.Changeset.Renamed)
                FollowRename(rename);
        });
    }

    /// <summary>
    /// Moves the location and the history entries at or below the renamed node to their new paths.
    /// </summary>
    private void FollowRename(NodeRename rename)
    {
        RebaseHistory(_backHistory, rename);
        RebaseHistory(_forwardHistory, rename);
        if (LocationPath?.ReplacePrefix(rename.OldPath, rename.NewPath) is not { } movedPath)
        {
            LocationChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        _logger.LogDebug("The location {OldPath} was renamed to {Path}", LocationPath, movedPath);
        if (LocationNode is { IsDetached: false } node && node.Path == movedPath)
        {
            // The graph moved the node along, only the pin has to follow it
            LocationPath = movedPath;
            SetLocation(node, Graph.Pin(movedPath, _locationFilter));
            LocationChanged?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            _ = ShowAsync(movedPath);
        }
    }

    private static void RebaseHistory(Stack<NodePath> history, NodeRename rename)
    {
        RefillHistory(history, [.. history.Select(path => path.ReplacePrefix(rename.OldPath, rename.NewPath) ?? path)]);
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

    private static void ThrowIfNoNodePath(NodePath path)
    {
        if (path.Scheme != NodePath.NodeScheme)
            throw new ArgumentException($"'{path}' is no '{NodePath.NodeScheme}://' path.", nameof(path));
    }

    private void Post(Action action)
    {
        if (_synchronizationContext is null)
            action();
        else
            _synchronizationContext.Post(_ => action(), null);
    }

    private readonly ILogger<FacetBrowser> _logger;
    private readonly FacetFilter _locationFilter;
    private readonly SynchronizationContext? _synchronizationContext;
    private readonly Stack<NodePath> _backHistory = new();
    private readonly Stack<NodePath> _forwardHistory = new();
    private PinHandle? _locationPin;
    private int _navigationVersion;
}
