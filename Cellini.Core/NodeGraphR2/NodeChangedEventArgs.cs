namespace Cellini.Core.NodeGraphR2;

public sealed class NodeChangedEventArgs(NodeChangeKinds kinds) : EventArgs
{
    public NodeChangeKinds Kinds { get; } = kinds;
}
