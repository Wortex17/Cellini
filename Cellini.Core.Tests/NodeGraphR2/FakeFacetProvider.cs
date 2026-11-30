using Cellini.Core.NodeGraphR2;
using Cellini.Core.VFS;

namespace Cellini.Core.Tests.NodeGraphR2;

/// <summary>
/// A facet provider for one Facet that answers from a function, and records the paths it was asked about.
/// </summary>
internal sealed class FakeFacetProvider(string facet, Func<NodePath, MaterializationAttemptResult> attempt, Func<NodePath, bool>? probe = null) : IFacetProvider
{
    public IReadOnlyCollection<string> Facets { get; } = [facet];

    /// <returns>The cnode paths of all materialization attempts so far.</returns>
    public List<NodePath> Attempts { get; } = [];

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
        lock (Attempts)
            Attempts.Add(cnodePath);
        return ValueTask.FromResult(attempt(cnodePath));
    }
}

internal sealed class FakeFacetData(string displayName) : FacetNodeData(displayName)
{
}
