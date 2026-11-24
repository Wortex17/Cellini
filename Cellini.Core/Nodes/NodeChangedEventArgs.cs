namespace Cellini.Core.Nodes;

public sealed class NodeChangedEventArgs(NodeChangeKinds kinds) : EventArgs
{
    public NodeChangeKinds Kinds { get; } = kinds;
}
