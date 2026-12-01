namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// A facet node: one interpretation of its <see cref="Subject"/> cnode, eg. <c>folder/album/01.mp3:music:</c>. Never virtual.
/// </summary>
/// <remarks>
/// An fnode is no child of its subject. It may have private children, listed by the provider of its Facet, eg. the tracks of an album.
/// </remarks>
public interface IFNode : INode
{
    /// <returns>The facet identifier, eg. <c>music</c>.</returns>
    string Facet { get; }

    /// <returns>The cnode this fnode is a Facet of.</returns>
    ICNode Subject { get; }

    /// <returns>The facet data, owned and disposed by this fnode.</returns>
    IFacetNodeData Data { get; }

    /// <returns>Why the provider could not fully provide the Facet, eg. unreadable tags, or <c>null</c>. The data may then be incomplete.</returns>
    NodeError? Error { get; }

    /// <returns>The known private child cnodes.</returns>
    IReadOnlyList<ICNode> Children { get; }

    /// <returns>The references of the fnode. Renamed by the graph with their targets, see <see cref="NodeChangeKinds.References"/>.</returns>
    IReadOnlyList<NodeReference> References { get; }
}
