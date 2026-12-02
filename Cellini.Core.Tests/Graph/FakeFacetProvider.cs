using Cellini.Core.Graph;
using Cellini.Core.VFS;

namespace Cellini.Core.Tests.Graph;

/// <summary>
/// A facet provider for one Facet that answers from a function, and records the paths it was asked about.
/// </summary>
internal sealed class FakeFacetProvider(string facet, Func<NodePath, MaterializationAttemptResult> attempt, Func<NodePath, bool>? probe = null) : IFacetProvider
{
    public IReadOnlyCollection<string> Facets { get; } = [facet];

    public IReadOnlyCollection<string> PrivateTreeFacets { get; } = [facet];

    /// <returns>The cnode paths of all materialization attempts so far.</returns>
    public List<NodePath> Attempts { get; } = [];

    /// <returns>The facet data of all attempts that gave some, in order.</returns>
    public List<IFacetNodeData> CreatedData { get; } = [];

    /// <returns>The private children per fnode path, delivered with this Facet as immediate Facet. Fnodes without an entry have none.</returns>
    public Dictionary<NodePath, string[]> PrivateChildren { get; } = [];

    /// <returns>The fnode paths of all private listings so far.</returns>
    public List<NodePath> PrivateListings { get; } = [];

    /// <returns>A provider that gives its Facet to exactly the given cnode paths, written without <c>node:///</c>.</returns>
    public static FakeFacetProvider ForPaths(string facet, params string[] paths)
    {
        var cnodePaths = paths.Select(path => NodePath.Parse("node:///" + path)).ToHashSet();
        return new FakeFacetProvider(
            facet,
            path => cnodePaths.Contains(path) ? MaterializationAttemptResult.Success(new FakeFacetData($"{facet} of {path.Name}")) : MaterializationAttemptResult.None,
            cnodePaths.Contains);
    }

    public ValueTask<bool> ProbeAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(probe?.Invoke(cnodePath) ?? false);
    }

    public ValueTask<MaterializationAttemptResult> AttemptMaterializationAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        var result = attempt(cnodePath);
        lock (Attempts)
        {
            Attempts.Add(cnodePath);
            if (result.Data is not null)
                CreatedData.Add(result.Data);
        }
        return ValueTask.FromResult(result);
    }

    public ValueTask<CNodeList> ListPrivateAsync(IFNode fnode, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        lock (PrivateListings)
            PrivateListings.Add(fnode.Path);
        var names = PrivateChildren.GetValueOrDefault(fnode.Path) ?? [];
        return ValueTask.FromResult(CNodeList.Create(names.Select(name => new CNodeListEntry(name, new ImmediateFacet(fnode.Facet, new FakeFacetData($"{fnode.Facet} of {name}"))))));
    }
}

internal sealed class FakeFacetData(string displayName) : FacetNodeData(displayName)
{
}
