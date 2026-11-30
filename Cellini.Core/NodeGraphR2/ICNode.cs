namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// A canonical node: a location, identified purely by its path. Carries the fnodes that interpret it, at most one per Facet.
/// </summary>
/// <remarks>
/// Virtual while it has no fnode, materialized once it has one.
/// Its parent is a cnode, or an fnode if it is a private child, eg. <c>album:music:/track1::</c> below fnode <c>album:music:</c>. Roots have none.
/// </remarks>
public interface ICNode : INode
{
    /// <returns>The parent cnode or fnode, or <c>null</c> for a root.</returns>
    INode? Parent { get; }

    /// <returns>The known canonical child cnodes. Private children hang off the fnodes instead.</returns>
    IReadOnlyList<ICNode> Children { get; }

    /// <returns>The fnodes of this cnode, at most one per Facet.</returns>
    IReadOnlyList<IFNode> FNodes { get; }

    /// <returns>Whether the cnode has no fnode.</returns>
    bool IsVirtual { get; }

    /// <returns>The fnode of <paramref name="facet"/>, or <c>null</c> if it has none.</returns>
    IFNode? GetFNode(string facet);
}
