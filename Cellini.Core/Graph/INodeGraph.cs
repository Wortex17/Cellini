using Cellini.Core.Assets;

namespace Cellini.Core.Graph;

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

    /// <returns>A name to show for <see cref="Root"/>, eg. <c>This PC</c>, given by the cnode provider.</returns>
    string RootDisplayName { get; }

    /// <returns>The Facets whose fnodes may have private trees, eg. <c>archive</c>, as declared by their providers.</returns>
    IReadOnlyCollection<string> PrivateTreeFacets { get; }

    /// <returns>The icon of <paramref name="facet"/>, an asset whose data is a <see cref="Imaging.SymbolicIcon"/>, as declared by its provider; <c>null</c> if it has none</returns>
    AssetRef? GetFacetIcon(string facet);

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
    /// Applies <paramref name="changeset"/>: deletes, adds, renames and dirtied paths, in this order, then raises <see cref="ChangesetApplied"/>.
    /// </summary>
    /// <remarks>
    /// Providers that implement <see cref="INodeChangeReporter"/> are applied automatically. Changesets are applied one after another.
    /// Deletes remove nodes even if they are retained. Adds are only materialized where they would be retained, ie. pinned or in the range of an expansion.
    /// A rename after which the node would not be retained is treated as a delete.
    /// A dirtied node is rematerialized, and if it is expanded its children are listed again. See design/NodeGraph.md, "Applying a changeset".
    /// </remarks>
    Task ApplyChangesetAsync(NodeChangeset changeset);

    /// <summary>
    /// Semi-forced refresh of the node at <paramref name="path"/>: runs the materialization attempts again for the Facets it is retained with,
    /// or for the Facets it has if it is not retained.
    /// </summary>
    /// <remarks>
    /// Each provider decides whether it replaces its fnode data, see <see cref="MaterializationAttemptResult.Unchanged"/>. An fnode that stays keeps its GUID.
    /// Fnodes may be added, and fnodes a provider no longer gives are dropped. Does nothing for unknown paths.
    /// </remarks>
    Task RematerializeAsync(NodePath path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Refreshes the node at <paramref name="path"/> as if it was dirtied, eg. when the user asks for it:
    /// rematerializes it, and if it is expanded lists its children again.
    /// </summary>
    /// <remarks>
    /// Does nothing for unknown paths. A listing in progress runs again once it is done.
    /// Completes once the node is rematerialized and the listing started, not when the listing is done.
    /// </remarks>
    /// <exception cref="ArgumentException">When <paramref name="path"/> is no <c>node://</c> path.</exception>
    Task RefreshAsync(NodePath path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Walks upwards from <paramref name="node"/> to the source behind it, eg. from a track or its lyrics to the mp3 file.
    /// </summary>
    /// <remarks>
    /// For an fnode: its own <see cref="NodeReferenceRole.Source"/> references if it has any; else, if its subject lies in the private tree of another Facet,
    /// the subject's fnode of that Facet; else the fnode the subject hangs off; else the canonical subject itself.
    /// A cnode in a private tree starts with its fnode of that tree's Facet. Reads the published node state, so it may be called from any thread.
    /// See design/NodeGraph.md, "Node references".
    /// </remarks>
    /// <returns>The source paths, eg. several parts of an episode. The targets may not be known nodes.</returns>
    IReadOnlyList<NodePath> GetSources(INode node);

    /// <returns>The known fnodes that reference <paramref name="target"/>, from the index of references by target.</returns>
    /// <exception cref="ArgumentException">When <paramref name="target"/> is no <c>node://</c> path.</exception>
    Task<IReadOnlyList<IFNode>> FindReferencingAsync(NodePath target);

    /// <summary>
    /// Raised from the update loop after a changeset was applied, with the changeset as reported.
    /// </summary>
    event EventHandler<NodeChangesetEventArgs>? ChangesetApplied;

    /// <summary>
    /// Runs the cleanup on the whole graph: discards the nodes that are not retained and may not stay, see design/NodeGraph.md, "Cleanup".
    /// </summary>
    /// <remarks>
    /// Does nothing if the cleanup is disabled, see <see cref="NodeGraphOptions.IsCleanupEnabled"/>.
    /// </remarks>
    Task CleanUpAsync();
}
