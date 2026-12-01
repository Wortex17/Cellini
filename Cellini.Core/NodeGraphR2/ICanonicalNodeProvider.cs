using Cellini.Core.VFS;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// The cnode provider: says which canonical children may exist. Does not interpret them, but may deliver immediate Facets along with them.
/// </summary>
/// <remarks>
/// One per graph. The default is backed by the VFS and delivers the <c>fs</c> fnodes as immediate Facets.
/// Calls may come concurrently from any thread. See design/NodeGraph.md, "Cnode provider".
/// </remarks>
public interface ICanonicalNodeProvider
{
    /// <returns>
    /// The Facets this provider delivers along with the cnodes it lists, declared up front, eg. <c>fs</c>.
    /// The graph skips their facet providers for the children of its listings.
    /// </returns>
    IReadOnlyCollection<string> ImmediateFacets { get; }

    /// <returns>A name to show for the root <c>node:///</c>, eg. <c>This PC</c>. The root is usually virtual, so no facet data names it.</returns>
    string RootDisplayName { get; }

    /// <summary>
    /// Canonical listing: which canonical children of the cnode at <paramref name="cnodePath"/> may exist?
    /// </summary>
    /// <remarks>
    /// Delivers only the immediate Facets in the filter of <paramref name="query"/>, and applies the restrictions it knows, eg. <c>folders-only</c>.
    /// Exceptions are turned into the children error of the node.
    /// </remarks>
    ValueTask<CNodeList> ListAsync(NodePath cnodePath, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken);
}
