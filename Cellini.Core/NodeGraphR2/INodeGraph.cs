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
    /// Materializing does not retain the node, and the cleanup runs once it is done. So a node nobody pinned is discarded right away,
    /// as are fnodes on the way to a target that could not be materialized. Use <see cref="PinAndMaterializeAsync"/> to keep it.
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

    /// <summary>
    /// Pins <paramref name="path"/>, so the node there is retained, now or once it exists. Creates nothing itself.
    /// </summary>
    /// <remarks>
    /// Takes effect in the update loop, before any update queued after this call.
    /// With an <paramref name="expansion"/>, the graph lists the children of the node once it exists, materializes them with the Facets of the query and keeps them while the pin lasts.
    /// The listing runs again whenever the merged query of the path changes. Follow it through <see cref="INode.ChildrenState"/> and the node's events.
    /// Disposing the handle removes the pin, cancels a listing nobody needs any more and runs the cleanup for the area of the pin.
    /// </remarks>
    /// <param name="filter">On a cnode path: which fnodes of the cnode are retained, <see cref="FacetFilter.None"/> if <c>null</c>. Ignored on an fnode path.</param>
    /// <param name="expansion">Asks to discover and keep the children, or <c>null</c> to only hold the node.</param>
    /// <exception cref="ArgumentException">When <paramref name="path"/> is no <c>node://</c> path.</exception>
    PinHandle Pin(NodePath path, FacetFilter? filter = null, ExpansionQuery? expansion = null);

    /// <summary>
    /// Pins <paramref name="path"/> first, then materializes it, so the cleanup after materializing does not discard the new node.
    /// </summary>
    /// <param name="filter">The filter of the pin, and for a cnode path the Facets to attempt. <see cref="FacetFilter.Any"/> if <c>null</c>.</param>
    /// <exception cref="ArgumentException">When <paramref name="path"/> is no <c>node://</c> path.</exception>
    Task<PinnedMaterializationResult> PinAndMaterializeAsync(NodePath path, FacetFilter? filter = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs the cleanup on the whole graph: discards the nodes that are not retained and may not stay, see design/NodeGraph.md, "Cleanup".
    /// </summary>
    /// <remarks>
    /// Does nothing if the cleanup is disabled, see <see cref="NodeGraphOptions.IsCleanupEnabled"/>.
    /// </remarks>
    Task CleanUpAsync();
}
