using Cellini.Core.Assets;
using System.IO.Compression;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.VFS;
using Cellini.Core.VFS.Watching;
using Microsoft.Extensions.Logging;

namespace Cellini.Lapidary.Archive;

/// <summary>
/// Provides the <c>archive</c> Facet of zip files, and lists their contents as private trees, eg. <c>folder/a.zip:archive:/sub/x.txt</c>.
/// </summary>
/// <remarks>
/// A canonical cnode gets the Facet if it is a <c>.zip</c> file starting with a zip signature. A cnode in the private tree of an archive gets it if the archive has that entry.
/// Directories without an entry of their own, which many zip files leave out, are derived from the paths of their contents.
/// Only archives in the file system are read. An archive inside an archive is an entry like any other, not opened again.
/// Every private listing watches the folder of its archive, and reports the listed fnode as dirtied when the archive changes, so the graph lists it again.
/// Applies the restriction <see cref="VFSCanonicalNodeProvider.FoldersOnly"/>. Reads the archive anew for every request, a cache can be added when needed.
/// </remarks>
public sealed class ArchiveFacetProvider(IVirtualFileSystem vfs, ILogger<ArchiveFacetProvider> logger) : IFacetProvider, INodeChangeReporter
{
    public IReadOnlyCollection<string> Facets { get; } = [ArchiveEntryData.Facet];

    public IReadOnlyCollection<string> PrivateTreeFacets { get; } = [ArchiveEntryData.Facet];

    public IReadOnlyDictionary<string, AssetRef> FacetIcons { get; } = new Dictionary<string, AssetRef> { [ArchiveEntryData.Facet] = FacetIconAssets.GetRef(ArchiveEntryData.Facet) };

    public event EventHandler<NodeChangeset>? ChangesetReported;

    public async ValueTask<bool> ProbeAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        if (!TryLocate(cnodePath, out var location))
            return false;
        if (location.EntryPath.Length == 0)
            return await IsZipFileAsync(location.ArchivePath, vfsProbe, cancellationToken);
        return FindEntry(await ReadContentsAsync(location.ArchivePath, vfsProbe, cancellationToken), location.EntryPath) is not null;
    }

    public async ValueTask<MaterializationAttemptResult> AttemptMaterializationAsync(NodePath cnodePath, string facet, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        if (!TryLocate(cnodePath, out var location))
            return MaterializationAttemptResult.None;
        if (location.EntryPath.Length == 0)
        {
            return await IsZipFileAsync(location.ArchivePath, vfsProbe, cancellationToken)
                ? MaterializationAttemptResult.Success(new ArchiveEntryData(location.ArchivePath.Name!, "", isDirectory: true))
                : MaterializationAttemptResult.None;
        }

        var contents = await ReadContentsAsync(location.ArchivePath, vfsProbe, cancellationToken);
        return FindEntry(contents, location.EntryPath) is { } entry
            ? MaterializationAttemptResult.Success(CreateData(entry))
            : MaterializationAttemptResult.None;
    }

    public async ValueTask<CNodeList> ListPrivateAsync(IFNode fnode, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        if (!TryLocate(fnode.Subject.Path, out var location))
            return CNodeList.Empty;

        // Watch first, so changes made while reading are reported and the graph lists again
        var watch = Watch(fnode.Path, location.ArchivePath);
        try
        {
            var contents = await ReadContentsAsync(location.ArchivePath, vfsProbe, cancellationToken);
            var prefix = location.EntryPath.Length == 0 ? "" : location.EntryPath + "/";
            var children = contents
                .Where(entry => entry.Path.StartsWith(prefix, StringComparison.Ordinal) && entry.Path.Length > prefix.Length && !entry.Path.AsSpan(prefix.Length).Contains('/'))
                .Where(entry => entry.IsDirectory || !query.HasRestriction(VFSCanonicalNodeProvider.FoldersOnly))
                .Select(entry => new CNodeListEntry(entry.Path[prefix.Length..], new ImmediateFacet(ArchiveEntryData.Facet, CreateData(entry))))
                .ToList();
            logger.LogDebug("Listed {Count} entries of {Path}", children.Count, fnode.Path);
            return CNodeList.Create(children, watch);
        }
        catch
        {
            watch.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Finds the archive file of <paramref name="cnodePath"/> and the entry it addresses in it.
    /// A cnode outside of any archive tree is an archive candidate itself, with an empty entry path.
    /// </summary>
    /// <returns>Whether the archive file is in the file system, ie. has a VFS path.</returns>
    private static bool TryLocate(NodePath cnodePath, out ArchiveLocation location)
    {
        location = default;
        // The steps above the cnode that are in the archive context belong to its tree, the first of them switched into it
        var rootIndex = -1;
        for (var index = cnodePath.Steps.Length - 2; index >= 0 && cnodePath.GetContext(index) == ArchiveEntryData.Facet; index--)
            rootIndex = index;

        if (rootIndex < 0)
        {
            if (!VFSNodePaths.TryToVFSPath(cnodePath, out var filePath) || filePath.IsRoot)
                return false;
            location = new ArchiveLocation(filePath, "");
            return true;
        }

        if (!VFSNodePaths.TryToVFSPath(cnodePath.GetSelfOrPrefix(rootIndex + 1).ToCnodePath(), out var archivePath))
            return false;
        location = new ArchiveLocation(archivePath, string.Join('/', cnodePath.Steps.Skip(rootIndex + 1).Select(step => step.Name)));
        return true;
    }

    /// <returns>Whether the file is named <c>.zip</c> and starts with a zip signature, ie. a local file header or the end record of an empty archive.</returns>
    private static async Task<bool> IsZipFileAsync(VFSPath filePath, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        if (!filePath.Name!.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return false;
        if (await vfsProbe.GetEntryAsync(filePath, cancellationToken: cancellationToken) is not { Kind: VFSEntryKind.File })
            return false;
        var header = await vfsProbe.ReadHeaderAsync(filePath, 4, cancellationToken: cancellationToken);
        return header.Span is [0x50, 0x4B, 0x03, 0x04] or [0x50, 0x4B, 0x05, 0x06];
    }

    /// <returns>All entries of the archive, including the directories that only show in the paths of their contents.</returns>
    /// <exception cref="InvalidDataException">When the file is no valid zip archive.</exception>
    private static async Task<IReadOnlyList<ArchiveEntryInfo>> ReadContentsAsync(VFSPath archivePath, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        await using var stream = await vfsProbe.OpenReadAsync(archivePath, cancellationToken: cancellationToken);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var entries = new Dictionary<string, ArchiveEntryInfo>(StringComparer.Ordinal);
        foreach (var zipEntry in archive.Entries)
        {
            // Some tools write '\' as separator
            var path = zipEntry.FullName.Replace('\\', '/').Trim('/');
            if (path.Length == 0)
                continue;
            var isDirectory = zipEntry.FullName.EndsWith('/') || zipEntry.FullName.EndsWith('\\');
            entries[path] = new ArchiveEntryInfo(path, isDirectory, isDirectory ? null : zipEntry.Length, zipEntry.LastWriteTime);

            // Directories on the way that have no entry of their own
            for (var separatorIndex = path.IndexOf('/'); separatorIndex > 0; separatorIndex = path.IndexOf('/', separatorIndex + 1))
                entries.TryAdd(path[..separatorIndex], new ArchiveEntryInfo(path[..separatorIndex], IsDirectory: true, null, null));
        }
        return [.. entries.Values];
    }

    private static ArchiveEntryInfo? FindEntry(IReadOnlyList<ArchiveEntryInfo> contents, string entryPath)
    {
        return contents.FirstOrDefault(entry => entry.Path == entryPath);
    }

    private static ArchiveEntryData CreateData(ArchiveEntryInfo entry)
    {
        var name = entry.Path[(entry.Path.LastIndexOf('/') + 1)..];
        return new ArchiveEntryData(name, entry.Path, entry.IsDirectory, entry.Size, entry.ModifiedTime);
    }

    /// <returns>
    /// A subscription on the archive file, reporting <paramref name="listedPath"/> as dirtied when the archive changes,
    /// and when it wakes up after being dormant or unavailable, as it may have missed changes then.
    /// </returns>
    private IVFSWatchSubscription Watch(NodePath listedPath, VFSPath archivePath)
    {
        // Changes of other files of the folder are not reported to a file subscription; an unknown change is, as it may concern the archive too
        var subscription = vfs.Subscribe(VFSWatchRequest.ForFile(archivePath, new VFSReason("archive listing", listedPath.ToString())), change =>
        {
            logger.LogTrace("{ArchivePath} changed ({ChangeKind}), reporting {Path} as dirtied", archivePath, change.Kind, listedPath);
            ReportDirtied(listedPath);
        });
        subscription.StateChanged += (_, e) =>
        {
            if (e.State != VFSWatchState.Awake)
            {
                logger.LogDebug("{ArchivePath} is {State}, so its changes are not reported until it is awake again", archivePath, e.State);
                return;
            }
            logger.LogDebug("{ArchivePath} is watched again and may have missed changes, reporting {Path} as dirtied", archivePath, listedPath);
            ReportDirtied(listedPath);
        };
        if (subscription.State != VFSWatchState.Awake)
            logger.LogDebug("{ArchivePath} is {State}, so its changes are not reported", archivePath, subscription.State);
        return subscription;
    }

    private void ReportDirtied(NodePath listedPath) => ChangesetReported?.Invoke(this, new NodeChangeset { Dirtied = [listedPath] });

    /// <param name="EntryPath">The path within the archive, empty for the archive itself.</param>
    private readonly record struct ArchiveLocation(VFSPath ArchivePath, string EntryPath);

    private sealed record ArchiveEntryInfo(string Path, bool IsDirectory, long? Size, DateTimeOffset? ModifiedTime);
}
