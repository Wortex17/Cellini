namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// A dynamically expandable and browsable collection of cnodes and fnodes. See design/NodeGraph.md.
/// </summary>
/// <remarks>
/// All changes run in the graph's serial update loop. Provider calls run outside it, and their results are queued back.
/// Events are raised from the loop, so clients marshal them to their own thread.
/// Only <c>node://</c> paths are accepted. Converting sugar schemes is not decided yet.
/// All members are thread safe.
/// </remarks>
public interface INodeGraph
{
    /// <returns>The root cnode of the local machine, <c>node:///</c>. Always known, usually virtual.</returns>
    ICNode Root { get; }

    /// <returns>The known cnode or fnode at <paramref name="path"/>, or <c>null</c>. Never discovers anything.</returns>
    INode? TryGetNode(NodePath path);

    /// <summary>
    /// Runs materialization attempts for the node at <paramref name="path"/>, without a listing.
    /// </summary>
    /// <remarks>
    /// Every fnode on the path before the target is materialized first, as private children hang off fnodes.
    /// Parent cnodes are only created once there is a reason to, ie. a Facet on the path or the target itself materializes. The chain is then built out.
    /// Nothing is created for a path that cannot be realized.
    /// Fnodes that already exist are kept, use rematerializing to refresh them.
    /// Materializing does not retain the node. Pin it, or it is subject to the cleanup.
    /// </remarks>
    /// <param name="filter">
    /// For a cnode path: the Facets to attempt, <see cref="FacetFilter.Any"/> if <c>null</c>.
    /// For an fnode path it is ignored, as its Facet is given by the path.
    /// </param>
    /// <exception cref="ArgumentException">When <paramref name="path"/> is no <c>node://</c> path.</exception>
    Task<MaterializationResult> MaterializeAsync(NodePath path, FacetFilter? filter = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Answers whether the node at <paramref name="path"/> is materialized or could be, with facet probes. Creates nothing.
    /// </summary>
    /// <remarks>
    /// Only the target is probed. Fnodes earlier on the path have to be known, as probing through private trees would need to materialize them.
    /// </remarks>
    /// <param name="filter">For a cnode path: the Facets to probe, <see cref="FacetFilter.Any"/> if <c>null</c>. Ignored for fnode paths.</param>
    /// <exception cref="ArgumentException">When <paramref name="path"/> is no <c>node://</c> path.</exception>
    Task<bool> CanMaterializeAsync(NodePath path, FacetFilter? filter = null, CancellationToken cancellationToken = default);
}
