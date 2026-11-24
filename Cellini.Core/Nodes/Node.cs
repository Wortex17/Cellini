using Cellini.Core.Paths;
using Cellini.Core.Store;

namespace Cellini.Core.Nodes;

/// <summary>
/// A browsable thing in a <see cref="INodeStore"/>: a folder, a file, a drive, later also archive entries, albums, ...
/// The store holds exactly one instance per node.
/// </summary>
/// <remarks>
/// Only the store changes nodes. Properties are snapshots that may change at any time, on any thread;
/// <see cref="Changed"/> tells which ones did.
/// </remarks>
public sealed class Node
{
    /// <summary>
    /// Identifies this instance for direct addressing within the running store.
    /// </summary>
    /// <remarks>Not stable: the same thing gets a new id after eviction or restart. Use <see cref="Path"/> to persist locations.</remarks>
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>
    /// The canonical path, the stable address of this node.
    /// </summary>
    /// <remarks>
    /// Changes when the node or one of its ancestors is renamed, see <see cref="INodeStore.RenameChild"/>.
    /// The instance stays the same then; <see cref="Changed"/> reports <see cref="NodeChangeKinds.Path"/>.
    /// </remarks>
    public NodePath Path { get; internal set; }

    /// <returns>The parent node, <c>null</c> for the store root</returns>
    public Node? Parent { get; }

    /// <returns>The component that created and owns this node</returns>
    public INodeProvider Owner { get; }

    public NodeAttributes Attributes { get; internal set; }

    /// <summary>
    /// The children as of the last discovery, in the order the owner reported them.
    /// </summary>
    /// <remarks>Empty until <see cref="ChildrenState"/> is <see cref="NodeChildrenState.Discovered"/>. Replaced as a whole on rediscovery.</remarks>
    public IReadOnlyList<Node> Children { get; internal set; } = [];

    public NodeChildrenState ChildrenState { get; internal set; }

    /// <returns>Whether a discovery of the children is running right now</returns>
    public bool IsDiscoveringChildren { get; internal set; }

    /// <returns>The error of the last children discovery, <c>null</c> unless <see cref="ChildrenState"/> is <see cref="NodeChildrenState.Failed"/></returns>
    public NodeError? ChildrenError { get; internal set; }

    /// <summary>
    /// Whether the node was removed from the store, eg. because the file was deleted.
    /// Detached nodes never come back; resolve <see cref="Path"/> again to find a successor.
    /// </summary>
    public bool IsDetached { get; internal set; }

    /// <summary>
    /// Raised after the node changed.
    /// </summary>
    /// <remarks>May be raised on any thread, never under the store lock.</remarks>
    public event EventHandler<NodeChangedEventArgs>? Changed;

    internal Node(NodePath path, Node? parent, INodeProvider owner, NodeAttributes attributes)
    {
        Path = path;
        Parent = parent;
        Owner = owner;
        Attributes = attributes;
    }

    public override string ToString() => Path.ToString();

    internal void RaiseChanged(NodeChangeKinds kinds)
    {
        if (kinds != NodeChangeKinds.None)
            Changed?.Invoke(this, new NodeChangedEventArgs(kinds));
    }

    // State owned by the store, guarded by its lock

    internal Dictionary<string, Node> KnownChildrenBySegment { get; } = new(StringComparer.Ordinal);

    internal int ChildrenDemandCount { get; set; }

    internal List<(object Visitor, NodeViewState State)> ViewStates { get; } = [];

    internal CancellationTokenSource? ChildrenDiscoveryCancellation { get; set; }

    internal bool IsChildrenDiscoveryPending { get; set; }

    internal bool IsChildrenDiscoveryRequestedAgain { get; set; }
}
