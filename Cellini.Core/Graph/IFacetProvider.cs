using System.Collections.Frozen;
using Cellini.Core.Assets;
using Cellini.Core.VFS;

namespace Cellini.Core.Graph;

/// <summary>
/// Provides the fnodes of one or more Facets, eg. <c>music</c>, and lists their private children.
/// </summary>
/// <remarks>
/// Contributed by modules and found through the <see cref="IFacetProviderLocator"/>.
/// Facet probes and materialization attempts get the cnode path and a VFS probe, and nothing else.
/// The VFS probe is a short-lived <see cref="CachingVFSReader"/> shared by the providers of one operation, so share checks and IO through it.
/// A provider must not rely on another provider being asked, as it may not be in the filter. Eg. the <c>music</c> provider reads through the VFS, not the <c>fs</c> fnode.
/// Calls may come concurrently from any thread. See design/NodeGraph.md, "Discovery".
/// </remarks>
public interface IFacetProvider
{
    /// <returns>The facet identifiers this provider provides fnodes for.</returns>
    IReadOnlyCollection<string> Facets { get; }

    /// <returns>
    /// The Facets of <see cref="Facets"/> whose fnodes may have private trees, eg. <c>archive</c>, declared up front.
    /// Browsers offer to browse into these, eg. "Browse as archive". Empty for Facets that only describe their cnode, eg. <c>fs</c>.
    /// </returns>
    IReadOnlyCollection<string> PrivateTreeFacets { get; }

    /// <returns>
    /// The icons of Facets of <see cref="Facets"/>, by Facet, eg. <c>archive</c> to <c>archive/icon</c>, see <see cref="FacetIconAssets"/>.
    /// The assets are defined by the module of the provider when it starts. Empty by default.
    /// </returns>
    IReadOnlyDictionary<string, AssetRef> FacetIcons => FrozenDictionary<string, AssetRef>.Empty;

    /// <summary>
    /// Facet probe: could the cnode at <paramref name="cnodePath"/> have the Facet <paramref name="facet"/>? Creates nothing.
    /// </summary>
    /// <remarks>
    /// Should be cheap. Most providers bow out early, eg. by the file extension.
    /// </remarks>
    ValueTask<bool> ProbeAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken);

    /// <summary>
    /// Materialization attempt: tries to give the cnode at <paramref name="cnodePath"/> the Facet <paramref name="facet"/>.
    /// </summary>
    /// <remarks>
    /// For a private child, eg. <c>a.zip:archive:/sub::</c>, the provider of that tree decides whether the child exists.
    /// Exceptions are treated as <see cref="MaterializationAttemptResult.Failure"/>.
    /// </remarks>
    ValueTask<MaterializationAttemptResult> AttemptMaterializationAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken);

    /// <summary>
    /// Private listing: which children exist below <paramref name="fnode"/>, in its Facet?
    /// </summary>
    /// <remarks>
    /// The children are cnodes, eg. the tracks below fnode <c>album:music:</c>, and each is expected to have the Facet of <paramref name="fnode"/>.
    /// So the listing delivers that Facet as an immediate Facet of every child. The graph attempts the other Facets of the filter.
    /// Providers without private trees return <see cref="CNodeList.Empty"/>. Exceptions are turned into the children error of the fnode.
    /// </remarks>
    ValueTask<CNodeList> ListPrivateAsync(IFNode fnode, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken);
}
