namespace Cellini.Core.Graph;

public sealed class NodeChangesetEventArgs(NodeChangeset changeset) : EventArgs
{
    /// <returns>The changeset as reported, including renames the graph treated as deletes.</returns>
    public NodeChangeset Changeset { get; } = changeset;
}
