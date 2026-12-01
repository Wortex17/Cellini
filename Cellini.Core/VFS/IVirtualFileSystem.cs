namespace Cellini.Core.VFS;

/// <summary>
/// The virtual file system the node graph is built on. Reads files and folders and watches folders for changes, addressed by <see cref="VFSPath"/>.
/// </summary>
/// <remarks>
/// Meant to be shared by every component that needs file data, eg. the VFS backed cnode provider and facet providers,
/// so they share watchers instead of each going to the disk.
/// The root lists the drives on Windows and is <c>/</c> on Linux.
/// All members are thread safe.
/// The members of <see cref="IVFSReader"/> read without any cache and track every operation, see <see cref="GetOngoingOperations"/>.
/// Use a <see cref="CachingVFSReader"/> to share reads within one operation.
/// </remarks>
public interface IVirtualFileSystem : IVFSReader
{
    /// <summary>
    /// Starts watching the folder at <paramref name="folderPath"/> for changes of its direct entries, until the returned subscription is disposed.
    /// </summary>
    /// <remarks>
    /// Subscriptions on the same folder share one watcher. The Windows root watches drives arriving and leaving.
    /// <paramref name="handleChange"/> is called on a background thread, never synchronously within this call. It should return quickly.
    /// Folders that cannot be watched, eg. vanished ones, never report changes. That is logged, not thrown.
    /// Cheap and non-blocking, so it may be called under a lock. To be replaced by subscriptions and watchers, see design/VFS.md, "Watching".
    /// </remarks>
    /// <exception cref="ArgumentException">When <paramref name="folderPath"/> has no native folder path on this system, eg. a network share for now.</exception>
    IDisposable Watch(VFSPath folderPath, Action<VFSChange> handleChange);

    /// <summary>
    /// Creates a reader whose operations carry <paramref name="reason"/>. A pure wrapper around the VFS, without a cache.
    /// </summary>
    VFSReader CreateReader(VFSReason reason);

    /// <summary>
    /// Creates a reader whose operations carry <paramref name="reason"/>, and that remembers its listings, entries and header reads until it is disposed.
    /// </summary>
    /// <remarks>
    /// Meant to be short-lived and passed around, eg. to every provider of one discovery pass, so they share their reads.
    /// </remarks>
    CachingVFSReader CreateCachingReader(VFSReason reason);

    /// <returns>A snapshot of the reads going on right now, eg. listings, header reads and open streams.</returns>
    IReadOnlyList<VFSOperation> GetOngoingOperations();
}
