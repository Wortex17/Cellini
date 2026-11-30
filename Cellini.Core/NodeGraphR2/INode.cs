namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// A node of the node graph: a cnode (<see cref="ICNode"/>) or an fnode (<see cref="IFNode"/>).
/// </summary>
/// <remarks>
/// Nodes are live objects owned by the graph. Only the graph changes them, in its update loop.
/// Their state is published as immutable values, so they may be read from any thread without locks.
/// Consumers keep the nodes they use alive with pins. A node that was discarded or deleted is <see cref="IsDetached"/> and never comes back:
/// if its path is discovered again, the graph creates a new node with a new <see cref="Id"/>.
/// See design/NodeGraph.md.
/// </remarks>
public interface INode
{
    /// <returns>Identifies the node across renames. Kept in memory only, never persisted.</returns>
    Guid Id { get; }

    /// <returns>The current path. Changes with renames, see <see cref="NodeChangeKinds.Path"/>.</returns>
    NodePath Path { get; }

    /// <returns>The name of the last step of the path. Fixed by the path, eg. <c>01.mp3</c>, never a display name.</returns>
    string Name { get; }

    /// <returns>Whether the node was discarded or deleted, and so is no longer part of the graph.</returns>
    bool IsDetached { get; }

    /// <returns>Whether the children of the node, canonical for a cnode or private for an fnode, have been listed.</returns>
    ChildrenListingState ChildrenState { get; }

    /// <returns>Why the last listing of the children failed, or <c>null</c>.</returns>
    NodeError? ChildrenError { get; }

    /// <summary>
    /// Raised from the graph's update loop when the node changed. Clients marshal it to their own thread, eg. the UI thread.
    /// </summary>
    event EventHandler<NodeChangedEventArgs>? Changed;
}
