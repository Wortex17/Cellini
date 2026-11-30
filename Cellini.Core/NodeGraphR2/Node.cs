namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Base class of <see cref="CNode"/> and <see cref="FNode"/>. Changed only by the graph, in its update loop.
/// </summary>
public abstract class Node : INode
{
    public Guid Id { get; } = Guid.NewGuid();

    public NodePath Path => _path;

    public string Name => _path.Name;

    public bool IsDetached => _isDetached;

    public ChildrenListingState ChildrenState => _childrenState;

    public NodeError? ChildrenError => _childrenError;

    public event EventHandler<NodeChangedEventArgs>? Changed;

    private protected Node(NodePath path)
    {
        _path = path;
    }

    public override string ToString() => _path.ToString();

    internal void MarkDetached() => _isDetached = true;

    /// <summary>
    /// Moves the node to <paramref name="path"/>, after a rename. Keeps its <see cref="Id"/>.
    /// </summary>
    internal void SetPath(NodePath path) => _path = path;

    internal void SetChildrenState(ChildrenListingState state, NodeError? error)
    {
        _childrenError = error;
        _childrenState = state;
    }

    internal void RaiseChanged(NodeChangeKinds kinds)
    {
        if (kinds != NodeChangeKinds.None)
            Changed?.Invoke(this, new NodeChangedEventArgs(kinds));
    }

    private volatile NodePath _path;
    private volatile bool _isDetached;
    private volatile ChildrenListingState _childrenState;
    private volatile NodeError? _childrenError;
}
