namespace Cellini.Core.Graph;

public sealed class NodeChangedEventArgs(NodeChangeKinds kinds) : EventArgs
{
    public NodeChangeKinds Kinds { get; } = kinds;
}
