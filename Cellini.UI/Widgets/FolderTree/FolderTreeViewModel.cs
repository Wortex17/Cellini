using System.Collections.ObjectModel;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.UI.Collections;
using Cellini.UI.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.UI.Widgets.FolderTree;

/// <summary>
/// Folder tree of a browser, like the navigation pane of Explorer. Highlights the browser's location and navigates on selection.
/// Shown in the Navigator pane of the file browser paradigm.
/// </summary>
/// <remarks>
/// The graph's root itself is not shown, its children (the drives on Windows) are the top level.
/// The root is always expanded. A location at the root highlights nothing.
/// Expands folders with <c>fs</c> and <see cref="VFSCanonicalNodeProvider.FoldersOnly"/>, and shows only containers, as other expansions of the same folder may list files.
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

    internal IUIDispatcher Dispatcher { get; }

    public FolderTreeViewModel(INodeGraphBrowser browser, IUIDispatcher dispatcher)
    {
        _browser = browser;
        Dispatcher = dispatcher;

        var root = browser.Graph.Root;
        _rootPin = ExpandFolders(root);
        root.Changed += HandleRootNodeChanged;
        browser.LocationChanged += HandleLocationChanged;
        SyncRootItems();
        HandleLocationChanged(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _browser.Graph.Root.Changed -= HandleRootNodeChanged;
        _browser.LocationChanged -= HandleLocationChanged;
        _rootPin.Dispose();
        foreach (var item in RootItems)
            item.Dispose();
        RootItems.Clear();
    }

    /// <summary>
    /// Called by items when their children changed, as the location to reveal may have become reachable.
    /// </summary>
    internal void HandleItemChildrenChanged() => AdvanceReveal();

    /// <summary>
    /// Pins <paramref name="folder"/> with an expansion for its subfolders, eg. when its item is expanded
    /// </summary>
    /// <returns>The pin, owned by the caller</returns>
    internal PinHandle ExpandFolders(ICNode folder) => _browser.Graph.Pin(folder.Path, _fsFilter, new ExpansionQuery(_fsFilter, VFSCanonicalNodeProvider.FoldersOnly));

    /// <remarks>Raised from the graph's update loop.</remarks>
    private void HandleRootNodeChanged(object? sender, NodeChangedEventArgs e)
    {
        if (e.Kinds.HasFlag(NodeChangeKinds.Children))
            Dispatcher.RunOrPost(SyncRootItems);
    }

    private void SyncRootItems()
    {
        var desiredItems = NodeOrdering.OrderForDisplay(_browser.Graph.Root.Children.Where(EntryNodes.IsContainer))
            .Select(GetOrCreateRootItem)
            .ToList();
        foreach (var removedItem in RootItems.SyncTo(desiredItems))
        {
            _rootItemsByNodeId.Remove(removedItem.Node!.Id);
            removedItem.Dispose();
        }
        AdvanceReveal();
    }

    private FolderTreeItemViewModel GetOrCreateRootItem(ICNode node)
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
        // The first step is the root, which has no item
        for (var stepCount = 2; stepCount <= path.Steps.Length; stepCount++)
        {
            var prefix = path.GetSelfOrPrefix(stepCount);
            var item = level.FirstOrDefault(candidate => candidate.Node?.Path == prefix);
            if (item is null)
                return; // Not listed yet, continues once the children arrive; never matches for a file, an fnode or a 404

            if (stepCount == path.Steps.Length)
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

    private static readonly FacetFilter _fsFilter = FacetFilter.Of(FsFacetData.Facet);

    private readonly INodeGraphBrowser _browser;
    private readonly PinHandle _rootPin;
    private readonly Dictionary<Guid, FolderTreeItemViewModel> _rootItemsByNodeId = [];
    private FolderTreeItemViewModel? _selectedItem;
    private NodePath? _revealedPath;
    private NodePath? _pendingRevealPath;
    private bool _isSyncingSelection;
}
