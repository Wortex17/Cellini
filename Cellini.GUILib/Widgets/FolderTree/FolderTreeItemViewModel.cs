using System.Collections.ObjectModel;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.GUILib.Collections;
using Cellini.GUILib.Nodes;
using Cellini.GUILib.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.GUILib.Widgets.FolderTree;

/// <summary>
/// A folder in the <see cref="FolderTreeViewModel"/>, or a placeholder child that makes a not yet listed folder expandable.
/// </summary>
public sealed class FolderTreeItemViewModel : ObservableObject, IDisposable
{
    /// <returns>The folder, <c>null</c> for a placeholder</returns>
    public ICNode? Node { get; }

    public bool IsPlaceholder => Node is null;

    public string Name => Node is null ? "Loading…" : NodeLabels.GetDataDisplayName(Node);

    public bool IsHidden => EntryData?.IsHidden ?? false;

    /// <summary>
    /// Whether the folder is a link to another location, eg. a symbolic link or a junction
    /// </summary>
    public bool IsLink => EntryData?.IsLink ?? false;

    public double Opacity => IsHidden || IsPlaceholder ? 0.55 : 1.0;

    public ObservableCollection<FolderTreeItemViewModel> Children { get; } = [];

    /// <summary>
    /// Whether the children are shown. Expanding pins the folder with an expansion for its subfolders, which lists and watches them.
    /// </summary>
    /// <remarks>Collapsing removes the pin, so the graph discards the children. Expanding again lists them anew.</remarks>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (Node is null || !SetProperty(ref _isExpanded, value))
                return;
            if (value)
            {
                _expansionPin ??= _tree.ExpandFolders(Node);
            }
            else
            {
                _expansionPin?.Dispose();
                _expansionPin = null;
            }
        }
    }

    internal FolderTreeItemViewModel(ICNode? node, FolderTreeViewModel tree)
    {
        Node = node;
        _tree = tree;
        if (node is null)
            return;
        _changes = new EntryNodeChangeSubscription(node, HandleNodeChanged);
        SyncChildren();
    }

    public void Dispose()
    {
        _changes?.Dispose();
        _expansionPin?.Dispose();
        _expansionPin = null;
        foreach (var child in Children)
            child.Dispose();
        Children.Clear();
    }

    private IEntryFacetData? EntryData => Node is null ? null : EntryNodes.GetEntryData(Node);

    /// <remarks>Raised from the graph's update loop.</remarks>
    private void HandleNodeChanged(NodeChangeKinds kinds)
    {
        _tree.Dispatcher.RunOrPost(() =>
        {
            if ((kinds & (NodeChangeKinds.Data | NodeChangeKinds.FNodes)) != 0)
            {
                OnPropertyChanged(nameof(Name));
                OnPropertyChanged(nameof(IsHidden));
                OnPropertyChanged(nameof(IsLink));
                OnPropertyChanged(nameof(Opacity));
            }
            if ((kinds & (NodeChangeKinds.Children | NodeChangeKinds.State | NodeChangeKinds.FNodes | NodeChangeKinds.Data)) != 0)
                SyncChildren();
        });
    }

    private void SyncChildren()
    {
        var node = Node!;
        if (node.IsDetached)
            return;

        List<FolderTreeItemViewModel> desiredChildren;
        switch (node.ChildrenState)
        {
            case ChildrenListingState.Listed or ChildrenListingState.Relisting or ChildrenListingState.PartiallyListed:
                // The expansion of the folder content may list files too
                desiredChildren = [.. NodeOrdering.OrderForDisplay(node.Children.Where(EntryNodes.IsContainer)).Select(GetOrCreateChild)];
                break;
            case ChildrenListingState.NotListed or ChildrenListingState.Listing when EntryNodes.IsContainer(node):
                // Show an expander until we know whether there are subfolders
                _placeholder ??= new FolderTreeItemViewModel(null, _tree);
                desiredChildren = [_placeholder];
                break;
            default:
                desiredChildren = [];
                break;
        }

        foreach (var removedChild in Children.SyncTo(desiredChildren))
        {
            if (removedChild.Node is { } removedNode)
                _childrenByNodeId.Remove(removedNode.Id);
            if (removedChild != _placeholder)
                removedChild.Dispose();
        }
        _tree.HandleItemChildrenChanged();
    }

    private FolderTreeItemViewModel GetOrCreateChild(ICNode childNode)
    {
        if (!_childrenByNodeId.TryGetValue(childNode.Id, out var child))
        {
            child = new FolderTreeItemViewModel(childNode, _tree);
            _childrenByNodeId.Add(childNode.Id, child);
        }
        return child;
    }

    private readonly FolderTreeViewModel _tree;
    private readonly EntryNodeChangeSubscription? _changes;
    private readonly Dictionary<Guid, FolderTreeItemViewModel> _childrenByNodeId = [];
    private FolderTreeItemViewModel? _placeholder;
    private PinHandle? _expansionPin;
    private bool _isExpanded;
}
