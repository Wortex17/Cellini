using Cellini.Core.Assets;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Graph.FileSystem;

/// <summary>
/// Provides the <c>fs</c> fnodes of canonical cnodes that are files, directories or drives, through the VFS.
/// </summary>
/// <remarks>
/// Asked where no listing delivered <c>fs</c> along with the cnode, eg. when materializing a path directly or for added paths.
/// The VFS backed cnode provider delivers it as immediate Facet otherwise. Has no private trees.
/// A path whose casing differs from the actual one, eg. <c>Album</c> for <c>album</c> on Windows, gets no Facet, as canonical paths carry the actual casing.
/// </remarks>
public sealed class FsFacetProvider(ILogger<FsFacetProvider> logger) : IFacetProvider
{
    public IReadOnlyCollection<string> Facets { get; } = [FsFacetData.Facet];

    public IReadOnlyCollection<string> PrivateTreeFacets { get; } = [];

    public IReadOnlyDictionary<string, AssetRef> FacetIcons { get; } = new Dictionary<string, AssetRef> { [FsFacetData.Facet] = FacetIconAssets.GetRef(FsFacetData.Facet) };

    public async ValueTask<bool> ProbeAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        return await GetEntryAsync(cnodePath, vfsProbe, cancellationToken) is not null;
    }

    public async ValueTask<MaterializationAttemptResult> AttemptMaterializationAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        return await GetEntryAsync(cnodePath, vfsProbe, cancellationToken) is { } entry
            ? MaterializationAttemptResult.Success(new FsFacetData(entry))
            : MaterializationAttemptResult.None;
    }

    public ValueTask<CNodeList> ListPrivateAsync(IFNode fnode, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(CNodeList.Empty);
    }

    /// <returns>The entry of a canonical cnode in its actual casing, or <c>null</c>. The roots have none.</returns>
    private async Task<VFSEntry?> GetEntryAsync(NodePath cnodePath, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        if (!VFSNodePaths.TryToVFSPath(cnodePath, out var vfsPath) || vfsPath.IsRoot)
            return null;
        var entry = await vfsProbe.GetEntryAsync(vfsPath, cancellationToken: cancellationToken);
        if (entry is not null && entry.Name != vfsPath.Name)
        {
            logger.LogDebug("{Path} differs in casing from the actual {Name}, so it gets no Facet", cnodePath, entry.Name);
            return null;
        }
        return entry;
    }
}
