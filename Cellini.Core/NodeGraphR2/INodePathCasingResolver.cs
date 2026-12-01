namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Looks up the actual casing of a node path typed or pasted by a user, eg. <c>node:///c:/users</c> for <c>node:///C:/Users</c>.
/// </summary>
/// <remarks>
/// The graph is strict about casing: a path that differs in casing from the actual one cannot be materialized.
/// So paths users enter go through this before navigating. Paths taken from nodes already carry the actual casing.
/// </remarks>
public interface INodePathCasingResolver
{
    /// <returns>
    /// <paramref name="path"/> with the steps it knows in their actual casing. Steps it cannot look up are kept as they are,
    /// so materializing the result reports why the path cannot be realized. Never fails.
    /// </returns>
    Task<NodePath> ResolveCasingAsync(NodePath path, CancellationToken cancellationToken = default);
}
