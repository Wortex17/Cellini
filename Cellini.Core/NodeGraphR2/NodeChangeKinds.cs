namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// What changed on a node, see <see cref="INode.Changed"/>.
/// </summary>
[Flags]
public enum NodeChangeKinds
{
    None = 0,
    /// <summary>Its child cnodes, canonical or private.</summary>
    Children = 1 << 0,
    /// <summary>The fnodes of a cnode.</summary>
    FNodes = 1 << 1,
    /// <summary>The facet data or error of an fnode.</summary>
    Data = 1 << 2,
    /// <summary>Loading state or errors, eg. whether its children are being listed.</summary>
    State = 1 << 3,
    /// <summary>Its path, after a rename.</summary>
    Path = 1 << 4,
    /// <summary>It was discarded or deleted, see <see cref="INode.IsDetached"/>. The last change it reports.</summary>
    Detached = 1 << 5,
    /// <summary>The references of an fnode, eg. after their target was renamed.</summary>
    References = 1 << 6,
}
