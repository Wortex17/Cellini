using Cellini.Core.VFS;
using Cellini.Core.VFS.Watching;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Graph.FileSystem;

/// <summary>
/// The default cnode provider, backed by the VFS: lists the files, directories and drives of canonical cnodes, with their <c>fs</c> fnodes as immediate Facets.
/// </summary>
/// <remarks>
/// Every listing comes with a VFS watch on the listed folder, which the graph keeps while the expansion lasts.
/// Its changes are reported as changesets: created entries as added, deleted as deleted, changed as dirtied, renamed as renamed,
/// and an overflowed watcher as the folder dirtied, so the graph lists it again.
/// Cnodes below a Facet have no canonical children in the file system, so their listings are empty.
/// Applies the restriction <see cref="FoldersOnly"/>. See design/NodeGraph.md, "Cnode provider".
/// </remarks>
public sealed class VFSCanonicalNodeProvider(IVirtualFileSystem vfs, ILogger<VFSCanonicalNodeProvider> logger) : ICanonicalNodeProvider, INodeChangeReporter
{
    /// <summary>
    /// The restriction to list only containers, ie. directories and drives, eg. for a navigation tree.
    /// </summary>
    public const string FoldersOnly = "folders-only";

    public IReadOnlyCollection<string> ImmediateFacets { get; } = [FsFacetData.Facet];

    /// <returns><c>This PC</c> on Windows, where the root lists the drives, <c>/</c> elsewhere.</returns>
    public string RootDisplayName { get; } = OperatingSystem.IsWindows() ? "This PC" : "/";

    public event EventHandler<NodeChangeset>? ChangesetReported;

    public async ValueTask<CNodeList> ListAsync(NodePath cnodePath, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        if (!VFSNodePaths.TryToVFSPath(cnodePath, out var folderPath))
            return CNodeList.Empty;

        // Watch first, so changes made while listing are reported and the graph lists again
        var watch = Watch(cnodePath, folderPath);
        try
        {
            var entries = await vfsProbe.ListAsync(folderPath, cancellationToken: cancellationToken);
            var withFs = query.Filter.Contains(FsFacetData.Facet);
            var listEntries = entries
                .Where(entry => entry.IsContainer || !query.HasRestriction(FoldersOnly))
                .Select(entry => withFs
                    ? new CNodeListEntry(entry.Name, new ImmediateFacet(FsFacetData.Facet, new FsFacetData(entry)))
                    : new CNodeListEntry(entry.Name))
                .ToList();
            logger.LogDebug("Listed {Count} entries of {Path}", listEntries.Count, cnodePath);
            return CNodeList.Create(listEntries, watch);
        }
        catch
        {
            watch.Dispose();
            throw;
        }
    }

    /// <returns>
    /// The subscription on the listed folder. When it wakes up after being dormant or unavailable, it may have missed changes,
    /// so the folder is reported as dirtied and the graph lists it again.
    /// </returns>
    private IVFSWatchSubscription Watch(NodePath cnodePath, VFSPath folderPath)
    {
        var subscription = vfs.Subscribe(VFSWatchRequest.ForFolder(folderPath, new VFSReason("listing", cnodePath.ToString())), change => Report(cnodePath, change));
        subscription.StateChanged += (_, e) =>
        {
            if (e.State != VFSWatchState.Awake)
            {
                logger.LogDebug("{Path} is {State}, so its changes are not reported until it is awake again", cnodePath, e.State);
                return;
            }
            logger.LogDebug("{Path} is watched again and may have missed changes, reporting it as dirtied", cnodePath);
            ChangesetReported?.Invoke(this, new NodeChangeset { Dirtied = [cnodePath] });
        };
        if (subscription.State != VFSWatchState.Awake)
            logger.LogDebug("{Path} is {State}, so its changes are not reported", cnodePath, subscription.State);
        return subscription;
    }

    private void Report(NodePath folderCnodePath, VFSChange change)
    {
        var changeset = change.Kind switch
        {
            VFSChangeKind.Created when TryGetChildPath(folderCnodePath, change.Name, out var path) => new NodeChangeset { Added = [path] },
            VFSChangeKind.Deleted when TryGetChildPath(folderCnodePath, change.Name, out var path) => new NodeChangeset { Deleted = [path] },
            VFSChangeKind.Changed when TryGetChildPath(folderCnodePath, change.Name, out var path) => new NodeChangeset { Dirtied = [path] },
            VFSChangeKind.Renamed when TryGetChildPath(folderCnodePath, change.OldName, out var oldPath) && TryGetChildPath(folderCnodePath, change.Name, out var newPath)
                => new NodeChangeset { Renamed = [new NodeRename(oldPath, newPath)] },
            // Something changed, but it is not known what. A dirtied expanded folder is listed again
            _ => new NodeChangeset { Dirtied = [folderCnodePath] },
        };
        logger.LogTrace("Reporting {Changeset} for {Change}", changeset, change);
        ChangesetReported?.Invoke(this, changeset);
    }

    private static bool TryGetChildPath(NodePath folderCnodePath, string? name, out NodePath path)
    {
        path = folderCnodePath;
        if (string.IsNullOrEmpty(name) || name is "." or "..")
            return false;
        path = folderCnodePath.Append(name);
        return true;
    }
}
