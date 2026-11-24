using System.Collections.ObjectModel;
using Cellini.Core.Nodes;
using Cellini.GUILib.Collections;
using Cellini.GUILib.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.GUILib.Widgets.FolderTree;

/// <summary>
/// A folder in the <see cref="FolderTreeViewModel"/>, or a placeholder child that makes a not yet discovered folder expandable.
/// </summary>
public sealed class FolderTreeItemViewModel : ObservableObject, IDisposable
{
    /// <returns>The folder, <c>null</c> for a placeholder</returns>
    public Node? Node { get; }

    public bool IsPlaceholder => Node is null;

    public string Name => Node?.Attributes.DisplayName ?? "Loading…";

    public bool IsHidden => Node?.Attributes.IsHidden ?? false;

    /// <summary>
    /// Whether the folder is a link to another location, eg. a symbolic link or a junction
    /// </summary>
    public bool IsLink => Node?.Attributes.IsLink ?? false;

    public double Opacity => IsHidden || IsPlaceholder ? 0.55 : 1.0;

    public ObservableCollection<FolderTreeItemViewModel> Children { get; } = [];

    /// <summary>
    /// Whether the children are shown. Expanding reports the folder as <see cref="NodeViewState.Expanded"/>, which discovers and observes its children.
    /// </summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (Node is null || !SetProperty(ref _isExpanded, value))
                return;
            if (value)
                _expandedLease ??= _tree.Browser.AcquireViewState(Node, NodeViewState.Expanded);
            else
            {
                // Keep the known children, like Explorer does; they refresh on the next expansion
                _expandedLease?.Dispose();
                _expandedLease = null;
            }
        }
    }

    internal FolderTreeItemViewModel(Node? node, FolderTreeViewModel tree)
    {
        Node = node;
        _tree = tree;
        if (node is null)
            return;
        node.Changed += HandleNodeChanged;
        SyncChildren();
    }

    public void Dispose()
    {
        if (Node is not null)
            Node.Changed -= HandleNodeChanged;
        _expandedLease?.Dispose();
        _expandedLease = null;
        foreach (var child in Children)
            child.Dispose();
        Children.Clear();
    }

    private void HandleNodeChanged(object? sender, NodeChangedEventArgs e)
    {
        _tree.Dispatcher.RunOrPost(() =>
        {
            if (e.Kinds.HasFlag(NodeChangeKinds.Attributes))
            {
                OnPropertyChanged(nameof(Name));
                OnPropertyChanged(nameof(IsHidden));
                OnPropertyChanged(nameof(IsLink));
                OnPropertyChanged(nameof(Opacity));
            }
            if (e.Kinds.HasFlag(NodeChangeKinds.Children) || e.Kinds.HasFlag(NodeChangeKinds.DiscoveryState))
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
            case NodeChildrenState.Discovered:
                desiredChildren = [.. NodeOrdering.OrderForDisplay(node.Children.Where(child => child.Attributes.IsContainer)).Select(GetOrCreateChild)];
                break;
            case NodeChildrenState.NotDiscovered when node.Attributes.IsContainer:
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

    private FolderTreeItemViewModel GetOrCreateChild(Node childNode)
    {
        if (!_childrenByNodeId.TryGetValue(childNode.Id, out var child))
        {
            child = new FolderTreeItemViewModel(childNode, _tree);
            _childrenByNodeId.Add(childNode.Id, child);
        }
        return child;
    }

    private readonly FolderTreeViewModel _tree;
    private readonly Dictionary<Guid, FolderTreeItemViewModel> _childrenByNodeId = [];
    private FolderTreeItemViewModel? _placeholder;
    private IDisposable? _expandedLease;
    private bool _isExpanded;
}
