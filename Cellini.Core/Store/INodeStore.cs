using Cellini.Core.Nodes;
using Cellini.Core.Paths;

namespace Cellini.Core.Store;

/// <summary>
/// Holds every live <see cref="Node"/>, exactly one instance per path, and drives their discovery.
/// Visitors (browsers, tree views, remote controls) report how they use nodes via <see cref="AcquireViewState"/>;
/// the store discovers and observes what they need.
/// </summary>
/// <remarks>Thread-safe. One instance per application, shared by all visitors.</remarks>
public interface INodeStore
{
    /// <returns>The scheme of all paths in this store, eg. <c>vfs</c></returns>
    string Scheme { get; }

    Node RootNode { get; }

    /// <returns>The live node with the given instance id, or <c>null</c></returns>
    Node? TryGetNode(Guid nodeId);

    /// <returns>The live node with the given path if it is already known, or <c>null</c>. Does not discover anything.</returns>
    Node? TryGetNode(NodePath path);

    /// <summary>
    /// Finds the node at <paramref name="path"/>, self-discovering every missing ancestor on the way without listing their children.
    /// </summary>
    /// <remarks>Never throws for missing or inaccessible nodes; those are reported via <see cref="NodeResolveResult.Error"/>.</remarks>
    Task<NodeResolveResult> ResolveAsync(NodePath path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registers that <paramref name="visitor"/> uses <paramref name="node"/> in the given <paramref name="state"/>.
    /// Leases are reference counted; the same visitor may hold several on the same node.
    /// </summary>
    /// <remarks>
    /// The first <see cref="NodeViewState.Visited"/> or <see cref="NodeViewState.Expanded"/> lease starts children discovery and observation,
    /// releasing the last one stops observation and cancels running discovery.
    /// </remarks>
    /// <returns>A lease that releases the view state when disposed.</returns>
    IDisposable AcquireViewState(object visitor, Node node, NodeViewState state);

    /// <summary>
    /// Marks the children of <paramref name="node"/> as stale, eg. after a change was observed or the user asked to refresh.
    /// Rediscovers them shortly if a visitor needs them, otherwise on the next visit.
    /// </summary>
    void InvalidateChildren(Node node);

    /// <summary>
    /// Re-keys the known child of <paramref name="parent"/> at <paramref name="oldSegment"/> to <paramref name="newSegment"/>, together with its known subtree.
    /// Called by owners that learn about renames, eg. from a file system watcher.
    /// </summary>
    /// <remarks>
    /// Node instances, view states and observation survive, so visitors stay where they are.
    /// Every re-keyed node raises <see cref="NodeChangeKinds.Path"/>.
    /// A known child at <paramref name="newSegment"/> is detached first, as the renamed one replaces it.
    /// Updates no attributes; invalidate the children of <paramref name="parent"/> afterwards to pick up the renamed child's new data.
    /// </remarks>
    /// <returns>Whether a known child was re-keyed. <c>false</c> if no child at <paramref name="oldSegment"/> is known, eg. as the parent was never listed.</returns>
    bool RenameChild(Node parent, string oldSegment, string newSegment);
}
