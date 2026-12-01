using System.Collections.Immutable;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// What a facet provider answers to a materialization attempt. Immutable.
/// </summary>
/// <remarks>
/// Not finding a Facet is no error, see <see cref="None"/>.
/// A provider that claims its Facet but fails to provide it decides how to report it:
/// with data and an error, so the fnode is created and carries the error,
/// or with an error only, so no fnode is created and the error goes into the result of the materialization.
/// See design/NodeGraph.md, "Materialization errors".
/// </remarks>
public sealed record MaterializationAttemptResult
{
    /// <returns>No Facet here. Creates nothing, and is no error. When rematerializing, the fnode is dropped.</returns>
    public static MaterializationAttemptResult None { get; } = new(null, null);

    /// <returns>
    /// Only when rematerializing: the provider keeps the data of its existing fnode, eg. as the file did not change.
    /// Treated as <see cref="None"/> where no fnode exists yet.
    /// </returns>
    public static MaterializationAttemptResult Unchanged { get; } = new(null, null) { IsUnchanged = true };

    /// <returns>Whether this is <see cref="Unchanged"/>.</returns>
    public bool IsUnchanged { get; private init; }

    /// <returns>The data of the new fnode, or <c>null</c> if none is created.</returns>
    public IFacetNodeData? Data { get; }

    /// <returns>Why the Facet could not be fully provided, or <c>null</c>.</returns>
    public NodeError? Error { get; }

    /// <returns>The references of the new fnode, eg. the <c>source</c> reference of a track to its mp3.</returns>
    public ImmutableArray<NodeReference> References { get; }

    private MaterializationAttemptResult(IFacetNodeData? data, NodeError? error, ImmutableArray<NodeReference> references = default)
    {
        Data = data;
        Error = error;
        References = references.IsDefault ? [] : references;
    }

    /// <param name="error">Why the data is incomplete, eg. unreadable tags. The fnode is created and carries it.</param>
    /// <param name="references">The references of the fnode, owned by the graph from then on.</param>
    public static MaterializationAttemptResult Success(IFacetNodeData data, NodeError? error = null, ImmutableArray<NodeReference> references = default) => new(data, error, references);

    /// <returns>The Facet is claimed but cannot be provided, eg. the file cannot be read. No fnode is created.</returns>
    public static MaterializationAttemptResult Failure(NodeError error) => new(null, error);
}
