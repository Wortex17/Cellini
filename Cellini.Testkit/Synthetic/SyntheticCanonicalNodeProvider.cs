using Cellini.Core.NodeGraphR2;
using Cellini.Core.NodeGraphR2.FileSystem;
using Cellini.Core.VFS;

namespace Cellini.Testkit.Synthetic;

/// <summary>
/// A cnode provider over a generated tree of folders and files mounted at <c>node:///</c>, without touching the disk. Made for mass data, eg. a folder of 50,000 files.
/// </summary>
/// <remarks>
/// Delivers <c>fs</c> as immediate Facet, as <see cref="FsFacetData"/> over generated entries, so clients see synthetic files like real ones.
/// Use <see cref="CreateFsProvider"/> for the <c>fs</c> facet provider of the same tree. Applies <see cref="VFSCanonicalNodeProvider.FoldersOnly"/>.
/// Changes made with <see cref="ChangeFiles"/> are reported as changesets, like a file watcher would.
/// Replaces <see cref="SyntheticNodeProvider"/> once the old node store is gone.
/// </remarks>
public sealed class SyntheticCanonicalNodeProvider(SyntheticFolder root) : ICanonicalNodeProvider, INodeChangeReporter
{
    public IReadOnlyCollection<string> ImmediateFacets { get; } = [FsFacetData.Facet];

    /// <returns>The name of the root folder of the tree.</returns>
    public string RootDisplayName { get; } = root.Name;

    public event EventHandler<NodeChangeset>? ChangesetReported;

    /// <returns>Number of listings so far, for checks that a scenario did not list more than expected.</returns>
    public int ListingCount => Volatile.Read(ref _listingCount);

    /// <returns>The node path of the folder reached from the root by <paramref name="folderNames"/>, eg. <c>node:///huge</c>.</returns>
    public static NodePath GetPath(params string[] folderNames)
    {
        var path = NodePath.Root;
        foreach (var folderName in folderNames)
            path = path.Append(folderName);
        return path;
    }

    /// <returns>The <c>fs</c> facet provider of this tree, eg. for materializing a folder directly.</returns>
    public IFacetProvider CreateFsProvider() => new SyntheticFsFacetProvider(_tree);

    public ValueTask<CNodeList> ListAsync(NodePath cnodePath, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _listingCount);
        if (!TryGetNames(cnodePath, out var names))
            return ValueTask.FromResult(CNodeList.Empty);
        var entries = _tree.TryList(names) ?? throw new DirectoryNotFoundException($"'{cnodePath}' is not a folder of the synthetic tree.");
        var withFs = query.Filter.Contains(FsFacetData.Facet);
        return ValueTask.FromResult(CNodeList.Create(entries
            .Where(entry => entry.IsContainer || !query.HasRestriction(VFSCanonicalNodeProvider.FoldersOnly))
            .Select(entry => withFs
                ? new CNodeListEntry(entry.Name, new ImmediateFacet(FsFacetData.Facet, new FsFacetData(entry)))
                : new CNodeListEntry(entry.Name))));
    }

    /// <summary>
    /// Adds and removes files of the folder at <paramref name="folderPath"/>, and reports the change as a changeset.
    /// </summary>
    /// <param name="addCount">Number of new files, named <c>added_N</c>.</param>
    /// <param name="removeCount">Number of files to remove, spread over the whole folder.</param>
    /// <exception cref="ArgumentException">When <paramref name="folderPath"/> is no folder of the tree.</exception>
    public void ChangeFiles(NodePath folderPath, int addCount, int removeCount)
    {
        if (!TryGetNames(folderPath, out var names))
            throw new ArgumentException($"'{folderPath}' is not a canonical path of the synthetic tree.", nameof(folderPath));
        var (added, removed) = _tree.ChangeFiles(names, addCount, removeCount);
        ChangesetReported?.Invoke(this, new NodeChangeset
        {
            Added = [.. added.Select(name => folderPath.Append(name))],
            Deleted = [.. removed.Select(name => folderPath.Append(name))],
        });
    }

    /// <returns>Whether <paramref name="cnodePath"/> is a canonical path, with the names of its steps below the root.</returns>
    internal static bool TryGetNames(NodePath cnodePath, out string[] names)
    {
        names = [];
        if (cnodePath.Scheme != NodePath.NodeScheme || cnodePath.Authority.Length > 0 || cnodePath.Steps.Any(step => step.FacetSwitch is not null))
            return false;
        names = [.. cnodePath.Steps.Skip(1).Select(step => step.Name)];
        return true;
    }

    private readonly SyntheticTree _tree = new(root);
    private int _listingCount;
}
