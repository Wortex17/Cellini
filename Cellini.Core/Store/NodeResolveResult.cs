using System.Diagnostics.CodeAnalysis;
using Cellini.Core.Nodes;

namespace Cellini.Core.Store;

/// <summary>
/// Outcome of <see cref="INodeStore.ResolveAsync"/>: either a node, or an error together with the closest existing ancestor.
/// </summary>
/// <param name="ClosestNode">The node itself on success, otherwise the deepest ancestor that could be resolved. <c>null</c> if not even the root matched.</param>
public sealed record NodeResolveResult(Node? Node, NodeError? Error, Node? ClosestNode)
{
    [MemberNotNullWhen(true, nameof(Node))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Node is not null;

    public static NodeResolveResult Success(Node node) => new(node, null, node);

    public static NodeResolveResult Failure(NodeError error, Node? closestNode) => new(null, error, closestNode);
}
