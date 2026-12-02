using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.VFS;

namespace Cellini.Testkit.Synthetic;

/// <summary>
/// The <c>fs</c> facet provider of a synthetic tree, see <see cref="SyntheticCanonicalNodeProvider.CreateFsProvider"/>.
/// </summary>
internal sealed class SyntheticFsFacetProvider(SyntheticTree tree) : IFacetProvider
{
    public IReadOnlyCollection<string> Facets { get; } = [FsFacetData.Facet];

    public IReadOnlyCollection<string> PrivateTreeFacets { get; } = [];

    public ValueTask<bool> ProbeAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(TryGetEntry(cnodePath) is not null);
    }

    public ValueTask<MaterializationAttemptResult> AttemptMaterializationAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(TryGetEntry(cnodePath) is { } entry
            ? MaterializationAttemptResult.Success(new FsFacetData(entry))
            : MaterializationAttemptResult.None);
    }

    public ValueTask<CNodeList> ListPrivateAsync(IFNode fnode, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(CNodeList.Empty);
    }

    private VFSEntry? TryGetEntry(NodePath cnodePath)
    {
        return SyntheticCanonicalNodeProvider.TryGetNames(cnodePath, out var names) ? tree.TryGetEntry(names) : null;
    }
}
