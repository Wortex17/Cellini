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

    public Task GoBackAsync()
    {
        if (!_backHistory.TryPop(out var path))
            return Task.CompletedTask;
        _logger.LogDebug("Going back to {NodePath}", path);
        if (LocationPath is not null)
            _forwardHistory.Push(LocationPath);
        return ShowAsync(path);
    }

    public Task GoForwardAsync()
    {
        if (!_forwardHistory.TryPop(out var path))
            return Task.CompletedTask;
        _logger.LogDebug("Going forward to {NodePath}", path);
        if (LocationPath is not null)
            _backHistory.Push(LocationPath);
        return ShowAsync(path);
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
        if (!e.Kinds.HasFlag(NodeChangeKinds.Detached))
            return;

        // The location was deleted or moved; resolve its path again, which shows a 404 unless something new is there
        var detachedNode = (Node)sender!;
        Post(() =>
        {
            if (LocationNode == detachedNode && LocationPath is { } path)
            {
                _logger.LogDebug("The location {NodePath} was detached, resolving it again", path);
                _ = ShowAsync(path);
            }
        });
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
