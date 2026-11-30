using System.Diagnostics.CodeAnalysis;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// The outcome of materializing a node: the node, or why it could not be materialized. Immutable.
/// </summary>
/// <param name="Node">The materialized node. An fnode may still carry an <see cref="IFNode.Error"/>.</param>
/// <param name="Error">Why no node could be materialized, eg. no provider gives a Facet for the path.</param>
public sealed record MaterializationResult(INode? Node, NodeError? Error)
{
    [MemberNotNullWhen(true, nameof(Node))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Node is not null;

    public static MaterializationResult Success(INode node) => new(node, null);

    public static MaterializationResult Failure(NodeError error) => new(null, error);
}
