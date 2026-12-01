using System.Collections.Immutable;

namespace Cellini.Core.NodeGraphR2;

public sealed class FNode : Node, IFNode
{
    public string Facet { get; }

    public ICNode Subject { get; }

    public IFacetNodeData Data => _data;

    public NodeError? Error => _error;

    public IReadOnlyList<ICNode> Children => _children;

    public IReadOnlyList<NodeReference> References => _references;

    /// <exception cref="ArgumentException">When <paramref name="path"/> addresses no fnode.</exception>
    internal FNode(NodePath path, CNode subject, IFacetNodeData data, NodeError? error, ImmutableArray<NodeReference> references) : base(path)
    {
        Facet = path.Facet ?? throw new ArgumentException($"'{path}' addresses a cnode, not an fnode.", nameof(path));
        Subject = subject;
        _data = data;
        _error = error;
        _references = references.IsDefault ? [] : references;
    }

    /// <summary>
    /// Replaces the references, eg. after their targets were renamed or the fnode was rematerialized.
    /// </summary>
    internal void SetReferences(ImmutableArray<NodeReference> references) => _references = references;

    internal void AddChild(CNode child) => _children = _children.Add(child);

    internal void RemoveChild(CNode child) => _children = _children.Remove(child);

    /// <summary>
    /// Replaces the facet data when rematerializing. Disposes the old data. The fnode keeps its <see cref="Node.Id"/>.
    /// </summary>
    internal void ReplaceData(IFacetNodeData data, NodeError? error)
    {
        var oldData = _data;
        _data = data;
        _error = error;
        if (!ReferenceEquals(oldData, data))
            oldData.Dispose();
    }

    private volatile IFacetNodeData _data;
    private volatile NodeError? _error;
    // Single writer, ie. the update loop. Replaced as a whole, so readers on other threads see either the old or the new list
    private ImmutableArray<ICNode> _children = [];
    private ImmutableArray<NodeReference> _references;
}
