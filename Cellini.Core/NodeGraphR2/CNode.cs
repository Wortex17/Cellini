using System.Collections.Immutable;

namespace Cellini.Core.NodeGraphR2;

public sealed class CNode : Node, ICNode
{
    public INode? Parent => _parent;

    public IReadOnlyList<ICNode> Children => _children;

    public IReadOnlyList<IFNode> FNodes => _fnodes;

    public bool IsVirtual => _fnodes.IsEmpty;

    /// <exception cref="ArgumentException">When <paramref name="path"/> addresses an fnode.</exception>
    internal CNode(NodePath path, INode? parent) : base(path)
    {
        if (!path.IsCnodePath)
            throw new ArgumentException($"'{path}' addresses an fnode, not a cnode.", nameof(path));
        _parent = parent;
    }

    public IFNode? GetFNode(string facet)
    {
        foreach (var fnode in _fnodes)
        {
            if (fnode.Facet == facet)
                return fnode;
        }
        return null;
    }

    internal void AddChild(CNode child) => _children = _children.Add(child);

    internal void AddFNode(FNode fnode) => _fnodes = _fnodes.Add(fnode);

    internal void RemoveChild(CNode child) => _children = _children.Remove(child);

    internal void RemoveFNode(FNode fnode) => _fnodes = _fnodes.Remove(fnode);

    /// <summary>
    /// Hangs the cnode off another parent, after a rename into another folder.
    /// </summary>
    internal void SetParent(INode parent) => _parent = parent;

    // Single writer, ie. the update loop. Replaced as a whole, so readers on other threads see either the old or the new list
    private ImmutableArray<ICNode> _children = [];
    private ImmutableArray<IFNode> _fnodes = [];
    private volatile INode? _parent;
}
