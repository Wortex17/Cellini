namespace Cellini.Core.Nodes;

public enum NodeChildrenState
{
    /// <summary>Children were never listed. <see cref="Node.Children"/> is empty.</summary>
    NotDiscovered,
    /// <summary>Children were listed at least once. They may be refreshed meanwhile, see <see cref="Node.IsDiscoveringChildren"/>.</summary>
    Discovered,
    /// <summary>The last listing failed, see <see cref="Node.ChildrenError"/>.</summary>
    Failed,
}
