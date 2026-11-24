namespace Cellini.Core.Nodes;

[Flags]
public enum NodeChangeKinds
{
    None = 0,
    Attributes = 1 << 0,
    Children = 1 << 1,
    /// <summary><see cref="Node.ChildrenState"/>, <see cref="Node.IsDiscoveringChildren"/> or <see cref="Node.ChildrenError"/> changed.</summary>
    DiscoveryState = 1 << 2,
    /// <summary>The node was removed from the store, see <see cref="Node.IsDetached"/>.</summary>
    Detached = 1 << 3,
    /// <summary><see cref="Node.Path"/> changed, as the node or one of its ancestors was renamed.</summary>
    Path = 1 << 4,
}
