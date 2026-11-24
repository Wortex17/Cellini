using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using Cellini.Core.Store;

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

    public FacetBrowser(INodeStore store)
    {
        _store = store;
        _synchronizationContext = SynchronizationContext.Current;
    }

    public Task NavigateAsync(NodePath path)
    {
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
        if (LocationPath is not null)
            _forwardHistory.Push(LocationPath);
        return ShowAsync(path);
    }

    public Task GoForwardAsync()
    {
        if (!_forwardHistory.TryPop(out var path))
            return Task.CompletedTask;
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

        var result = await _store.ResolveAsync(path);
        if (navigationVersion != _navigationVersion)
            return;

        IsResolvingLocation = false;
        if (result.IsSuccess)
        {
            // Show the canonical path, eg. with the actual casing
            LocationPath = result.Node.Path;
            SetLocationNode(result.Node);
        }
        else
            LocationError = result.Error;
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
                _ = ShowAsync(path);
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
    private readonly SynchronizationContext? _synchronizationContext;
    private readonly Stack<NodePath> _backHistory = new();
    private readonly Stack<NodePath> _forwardHistory = new();
    private IDisposable? _locationLease;
    private int _navigationVersion;
}
