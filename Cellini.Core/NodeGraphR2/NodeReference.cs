namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// A node path held by an fnode, with a role. Immutable.
/// </summary>
/// <remarks>
/// Given by the provider of the fnode, along with its facet data, and owned by the graph, which renames it with its target.
/// An active reference is tracked by the graph and retains its target cnode, as a pin with filter "none" would. A passive one is only read and possibly followed.
/// See design/NodeGraph.md, "Node references".
/// </remarks>
/// <param name="Target">The referenced node path, eg. the mp3 file of a track.</param>
public sealed record NodeReference(NodePath Target, NodeReferenceRole Role = NodeReferenceRole.None, bool IsActive = false)
{
    public static NodeReference Source(NodePath target, bool isActive = true) => new(target, NodeReferenceRole.Source, isActive);

    public override string ToString() => $"{(IsActive ? "active" : "passive")} {Role} reference to {Target}";
}

public enum NodeReferenceRole
{
    None,
    /// <summary>The data of the fnode comes from the target, eg. a track from its mp3 file. Followed by the source walk.</summary>
    Source,
}
