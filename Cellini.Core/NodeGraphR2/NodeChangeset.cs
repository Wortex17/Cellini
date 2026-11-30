using System.Collections.Immutable;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Changes a provider reports to the graph: node paths that were added, deleted, renamed or dirtied. Immutable.
/// </summary>
/// <remarks>
/// Any provider may report any path, also paths of other providers. The graph applies deletes, adds, renames and dirtied paths in this order,
/// each sorted parents before children, then raises <see cref="INodeGraph.ChangesetApplied"/> with the changeset as reported.
/// See design/NodeGraph.md, "Reactive graph".
/// </remarks>
public sealed record NodeChangeset
{
    public ImmutableArray<NodePath> Added { get; init; } = [];

    public ImmutableArray<NodePath> Deleted { get; init; } = [];

    public ImmutableArray<NodeRename> Renamed { get; init; } = [];

    /// <returns>Paths whose data may have changed. The graph rematerializes them.</returns>
    public ImmutableArray<NodePath> Dirtied { get; init; } = [];

    public bool IsEmpty => Added.IsEmpty && Deleted.IsEmpty && Renamed.IsEmpty && Dirtied.IsEmpty;

    public override string ToString() => $"{Added.Length} added, {Deleted.Length} deleted, {Renamed.Length} renamed, {Dirtied.Length} dirtied";
}

/// <summary>
/// A node moved from <paramref name="OldPath"/> to <paramref name="NewPath"/>, eg. a renamed file.
/// </summary>
public sealed record NodeRename(NodePath OldPath, NodePath NewPath);
