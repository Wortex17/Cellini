using System.Collections.ObjectModel;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.UI.Nodes;
using Cellini.UI.Preferences;
using Cellini.UI.Threading;
using Cellini.UI.Widgets.NodeActions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.UI.Widgets.FolderContent;

/// <summary>
/// The content of the browser's location: its children as details list or icon grid, or an error page.
/// Shown in the Browser pane of the file browser paradigm.
/// </summary>
/// <remarks>
/// Expands a container location while it shows it, so the graph lists its children and keeps them up to date:
/// a cnode with <c>fs</c>, an fnode with its own Facet, eg. <c>a.zip:archive:</c> with <c>archive</c>, which lists its private tree.
/// </remarks>
public sealed class FolderContentViewModel : ObservableObject, IDisposable
{
    /// <summary>
    /// The details view, which also decides the order of the items in every view
    /// </summary>
    public FolderContentGridViewModel Grid { get; }

    /// <summary>
    /// The children of the location, in the order of <see cref="Grid"/>
    /// </summary>
    public ObservableCollection<FolderItemViewModel> Items => Grid.Rows;

    public FolderContentViewMode ViewMode
    {
        get => _viewMode;
        set
        {
            if (!SetProperty(ref _viewMode, value))
                return;
            OnPropertyChanged(nameof(IsDetailsView));
            OnPropertyChanged(nameof(IsIconsView));
        }
    }

    public bool IsDetailsView
    {
        get => ViewMode == FolderContentViewMode.Details;
        set
        {
            if (value)
                ViewMode = FolderContentViewMode.Details;
        }
    }

    public bool IsIconsView
    {
        get => ViewMode == FolderContentViewMode.Icons;
        set
        {
            if (value)
                ViewMode = FolderContentViewMode.Icons;
        }
    }

    /// <returns>Whether the location is being materialized or its children are being listed</returns>
    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetProperty(ref _isLoading, value))
                RaiseHintsChanged();
        }
    }

    /// <returns>Whether to show a loading hint instead of the (empty) content</returns>
    public bool IsLoadingWithoutItems => IsLoading && Items.Count == 0 && ErrorPage is null;

    /// <returns>Whether to show an "empty folder" hint</returns>
    public bool IsEmptyFolder => !IsLoading && Items.Count == 0 && ErrorPage is null && _node is not null;

    /// <returns>The page to show instead of the content, <c>null</c> if the content can be shown</returns>
    public ErrorPageViewModel? ErrorPage
    {
        get => _errorPage;
        private set
        {
            if (!SetProperty(ref _errorPage, value))
                return;
            OnPropertyChanged(nameof(HasErrorPage));
            OnPropertyChanged(nameof(HasContent));
            RaiseHintsChanged();
        }
    }

    public bool HasErrorPage => ErrorPage is not null;

    public bool HasContent => ErrorPage is null;

    /// <summary>
    /// The selected items, reported by the view via <see cref="SetSelection"/>
    /// </summary>
    public IReadOnlyList<FolderItemViewModel> SelectedItems { get; private set; } = [];

    public int SelectedCount => SelectedItems.Count;

    /// <summary>
    /// The actions of the selected items, eg. for their context menu; <see cref="NodeActionsViewModel.RunDefaultActionsCommand"/> is what Enter does
    /// </summary>
    public NodeActionsViewModel SelectionActions { get; }

    /// <summary>
    /// The actions of the location itself, eg. for a context menu on empty space
    /// </summary>
    public NodeActionsViewModel LocationActions { get; }

    /// <summary>
    /// Opens an item, like a double click in Explorer: runs its default actions, eg. enters a folder or opens a file with its default application.
    /// </summary>
    public IAsyncRelayCommand<FolderItemViewModel?> OpenItemCommand { get; }

    /// <param name="preferences">The user's GUI settings; the grid keeps its layout in a scope of them</param>
    /// <param name="selectionActions">Follows the selection from now on; owned by the caller</param>
    /// <param name="locationActions">Follows the location, kept by the caller; owned by the caller</param>
    public FolderContentViewModel(INodeGraphBrowser browser, IUIDispatcher dispatcher, IUserPreferences preferences, NodeActionsViewModel selectionActions, NodeActionsViewModel locationActions)
    {
        _browser = browser;
        _dispatcher = dispatcher;
        SelectionActions = selectionActions;
        LocationActions = locationActions;
        _gridPreferences = UserPreferencesContext.Default.CreateScope(preferences, "folderContent.details");
        Grid = new FolderContentGridViewModel(_gridPreferences);
        OpenItemCommand = new AsyncRelayCommand<FolderItemViewModel?>(OpenItemAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        Items.CollectionChanged += (_, _) => RaiseHintsChanged();

        browser.LocationChanged += HandleLocationChanged;
        Rebind();
    }

    public void Dispose()
    {
        _browser.LocationChanged -= HandleLocationChanged;
        BindNode(null);
        _expansionPin?.Dispose();
        _expansionPin = null;
        ClearItems();
        Grid.Dispose();
        _gridPreferences.Dispose();
    }

    /// <summary>
    /// Takes the selection of the view, eg. after a click or Ctrl+A
    /// </summary>
    public void SetSelection(IReadOnlyList<FolderItemViewModel> items)
    {
        if (items.SequenceEqual(SelectedItems))
            return;
        SelectedItems = items;
        OnPropertyChanged(nameof(SelectedItems));
        OnPropertyChanged(nameof(SelectedCount));
        SelectionActions.SetNodes([.. items.Select(item => item.Node)]);
    }

    private Task OpenItemAsync(FolderItemViewModel? item)
    {
        return item is null ? Task.CompletedTask : SelectionActions.RunDefaultActionsAsync([item.Node]);
    }

    private void RaiseHintsChanged()
    {
        OnPropertyChanged(nameof(IsLoadingWithoutItems));
        OnPropertyChanged(nameof(IsEmptyFolder));
    }

    private void HandleLocationChanged(object? sender, EventArgs e) => _dispatcher.RunOrPost(Rebind);

    /// <remarks>Raised from the graph's update loop.</remarks>
    private void HandleNodeChanged(NodeChangeKinds kinds)
    {
        if ((kinds & (NodeChangeKinds.Children | NodeChangeKinds.State | NodeChangeKinds.FNodes | NodeChangeKinds.Data)) != 0)
            _dispatcher.RunOrPost(Refresh);
    }

    private void Rebind()
    {
        if (_browser.LocationNode != _node)
        {
            BindNode(_browser.LocationNode);
            ClearItems();
            SetSelection([]);
            Expand(_node);
        }
        Refresh();
    }

    private void BindNode(INode? node)
    {
        _nodeChanges?.Dispose();
        _nodeChanges = null;
        _node = node;
        if (_node is not null)
            _nodeChanges = new EntryNodeChangeSubscription(_node, HandleNodeChanged);
    }

    /// <summary>
    /// Replaces the expansion of the previous location, so only the shown location is listed and watched
    /// </summary>
    private void Expand(INode? node)
    {
        _expansionPin?.Dispose();
        _expansionPin = null;
        if (node is null || !EntryNodes.IsContainer(node))
            return;
        // The children of an fnode are its private tree, described by its own Facet
        var filter = node is IFNode fnode ? FacetFilter.Of(fnode.Facet) : _fsFilter;
        _expansionPin = _browser.Graph.Pin(node.Path, filter, new ExpansionQuery(filter));
    }

    private void Refresh()
    {
        var node = _node;
        var isContainer = node is not null && EntryNodes.IsContainer(node);
        IsLoading = _browser.IsMaterializingLocation
            || (isContainer && node!.ChildrenState is ChildrenListingState.NotListed or ChildrenListingState.Listing or ChildrenListingState.Relisting or ChildrenListingState.PartiallyListed);

        if (_browser.LocationError is { } locationError)
            ErrorPage = ErrorPageViewModel.ForError(locationError, _browser.LocationPath, _browser);
        else if (node is { ChildrenState: ChildrenListingState.Failed, ChildrenError: { } childrenError })
            ErrorPage = ErrorPageViewModel.ForError(childrenError, node.Path, _browser);
        else if (node is not null && !isContainer)
            ErrorPage = ErrorPageViewModel.ForFile(node.Path, _browser);
        else if (ErrorPage is not null)
            ErrorPage = null;

        if (node is null || ErrorPage is not null)
        {
            ClearItems();
            return;
        }

        IReadOnlyList<ICNode> children = node switch
        {
            ICNode cnode => cnode.Children,
            IFNode fnode => fnode.Children,
            _ => [],
        };
        foreach (var removedItem in Grid.SetRows(children.Select(GetOrCreateItem)))
        {
            _itemsByNodeId.Remove(removedItem.Node.Id);
            removedItem.Dispose();
        }
    }

    private FolderItemViewModel GetOrCreateItem(ICNode node)
    {
        if (!_itemsByNodeId.TryGetValue(node.Id, out var item))
        {
            item = new FolderItemViewModel(node, _dispatcher);
            _itemsByNodeId.Add(node.Id, item);
        }
        return item;
    }

    private void ClearItems()
    {
        foreach (var item in Grid.SetRows([]))
            item.Dispose();
        _itemsByNodeId.Clear();
    }

    private static readonly FacetFilter _fsFilter = FacetFilter.Of(FsFacetData.Facet);

    private readonly INodeGraphBrowser _browser;
    private readonly IUIDispatcher _dispatcher;
    private readonly UserPreferencesScope _gridPreferences;
    private readonly Dictionary<Guid, FolderItemViewModel> _itemsByNodeId = [];
    private INode? _node;
    private EntryNodeChangeSubscription? _nodeChanges;
    private PinHandle? _expansionPin;
    private FolderContentViewMode _viewMode;
    private bool _isLoading;
    private ErrorPageViewModel? _errorPage;
}
