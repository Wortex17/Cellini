using System.Collections.ObjectModel;
using Cellini.Core.Browsing;
using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Cellini.GUILib.Collections;
using Cellini.GUILib.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.GUILib.Widgets.FolderTree;

/// <summary>
/// Folder tree of a browser, like the navigation pane of Explorer. Highlights the browser's location and navigates on selection.
/// </summary>
/// <remarks>
/// The store root itself is not shown, its children (the drives on Windows) are the top level.
/// The root is always expanded. A location at the root highlights nothing.
/// </remarks>
public sealed class FolderTreeViewModel : ObservableObject, IDisposable
{
    public ObservableCollection<FolderTreeItemViewModel> RootItems { get; } = [];

    /// <summary>
    /// The highlighted folder. Setting it from the view navigates there, like a single click in Explorer's navigation pane.
    /// </summary>
    public FolderTreeItemViewModel? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (!SetProperty(ref _selectedItem, value) || _isSyncingSelection || value?.Node is not { } node)
                return;
            if (_browser.LocationPath != node.Path)
                _ = _browser.NavigateAsync(node.Path);
        }
    }

    internal IFacetBrowser Browser => _browser;

    internal IUIDispatcher Dispatcher { get; }

    public FolderTreeViewModel(INodeStore store, IFacetBrowser browser, IUIDispatcher dispatcher)
    {
        _store = store;
        _browser = browser;
        Dispatcher = dispatcher;

        _rootLease = browser.AcquireViewState(store.RootNode, NodeViewState.Expanded);
        store.RootNode.Changed += HandleRootNodeChanged;
        browser.LocationChanged += HandleLocationChanged;
        SyncRootItems();
        HandleLocationChanged(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _store.RootNode.Changed -= HandleRootNodeChanged;
        _browser.LocationChanged -= HandleLocationChanged;
        _rootLease.Dispose();
        foreach (var item in RootItems)
            item.Dispose();
        RootItems.Clear();
    }

    /// <summary>
    /// Called by items when their children changed, as the location to reveal may have become reachable.
    /// </summary>
    internal void HandleItemChildrenChanged() => AdvanceReveal();

    private void HandleRootNodeChanged(object? sender, NodeChangedEventArgs e)
    {
        if (e.Kinds.HasFlag(NodeChangeKinds.Children))
            Dispatcher.RunOrPost(SyncRootItems);
    }

    private void SyncRootItems()
    {
        var desiredItems = NodeOrdering.OrderForDisplay(_store.RootNode.Children.Where(child => child.Attributes.IsContainer))
            .Select(GetOrCreateRootItem)
            .ToList();
        foreach (var removedItem in RootItems.SyncTo(desiredItems))
        {
            _rootItemsByNodeId.Remove(removedItem.Node!.Id);
            removedItem.Dispose();
        }
        AdvanceReveal();
    }

    private FolderTreeItemViewModel GetOrCreateRootItem(Node node)
    {
        if (!_rootItemsByNodeId.TryGetValue(node.Id, out var item))
        {
            item = new FolderTreeItemViewModel(node, this);
            _rootItemsByNodeId.Add(node.Id, item);
        }
        return item;
    }

    private void HandleLocationChanged(object? sender, EventArgs e)
    {
        Dispatcher.RunOrPost(() =>
        {
            var locationPath = _browser.LocationPath;
            // Re-resolving the same path, eg. after the location was deleted, must still drop a highlight of the detached node
            if (locationPath == _revealedPath && _selectedItem?.Node is { IsDetached: false } selectedNode && selectedNode.Path == locationPath)
                return;

            _revealedPath = locationPath;
            _pendingRevealPath = locationPath;
            // Highlight nothing until the location is found, eg. for the root or a 404
            SetSelectionSilently(null);
            AdvanceReveal();
        });
    }

    /// <summary>
    /// Expands the ancestors of the pending location one by one as their children get discovered, then selects it.
    /// </summary>
    private void AdvanceReveal()
    {
        if (_pendingRevealPath is not { } path)
            return;
        if (path.IsRoot)
        {
            _pendingRevealPath = null;
            return;
        }

        IList<FolderTreeItemViewModel> level = RootItems;
        for (var segmentCount = 1; segmentCount <= path.Segments.Length; segmentCount++)
        {
            var prefix = path.Truncate(segmentCount);
            var item = level.FirstOrDefault(candidate => candidate.Node?.Path == prefix);
            if (item is null)
                return; // Not discovered yet, continues once the children arrive; never matches for a file or a 404

            if (segmentCount == path.Segments.Length)
            {
                _pendingRevealPath = null;
                SetSelectionSilently(item);
                return;
            }
            item.IsExpanded = true;
            level = item.Children;
        }
    }

    private void SetSelectionSilently(FolderTreeItemViewModel? item)
    {
        _isSyncingSelection = true;
        try
        {
            SelectedItem = item;
        }
        finally
        {
            _isSyncingSelection = false;
        }
    }

    private readonly INodeStore _store;
    private readonly IFacetBrowser _browser;
    private readonly IDisposable _rootLease;
    private readonly Dictionary<Guid, FolderTreeItemViewModel> _rootItemsByNodeId = [];
    private FolderTreeItemViewModel? _selectedItem;
    private NodePath? _revealedPath;
    private NodePath? _pendingRevealPath;
    private bool _isSyncingSelection;
}
