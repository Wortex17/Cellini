using Cellini.Core.VFS.Watching;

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
    /// Cheap and non-blocking, so it may be called under a lock. A folder subscription with priority normal, see <see cref="Subscribe"/>, which replaces it.
    /// </remarks>
    IDisposable Watch(VFSPath folderPath, Action<VFSChange> handleChange);

    /// <summary>
    /// Starts watching what <paramref name="request"/> asks for, until the returned subscription is disposed. See design/VFS.md, "Watching".
    /// </summary>
    /// <remarks>
    /// Subscriptions on the same folder share one watcher, eg. a folder subscription and file subscriptions in it.
    /// <paramref name="handleChange"/> is told about the changes that match the subscription, on a background thread, never synchronously within this call.
    /// It should return quickly. A path that cannot be watched gives an <see cref="VFSWatchState.Unavailable"/> subscription, not an exception.
    /// At the capacity of <see cref="VFSWatchOptions"/>, the watchers of the lowest priority go dormant.
    /// Cheap and non-blocking, so it may be called under a lock.
    /// </remarks>
    /// <exception cref="ArgumentException">When <paramref name="request"/> asks for a file at the root, a filter on a file, or following a folder.</exception>
    IVFSWatchSubscription Subscribe(VFSWatchRequest request, Action<VFSChange> handleChange);

    /// <returns>A snapshot of the watchers with the subscriptions each one serves, eg. for analytics</returns>
    IReadOnlyList<VFSWatcherInfo> GetWatchers();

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
