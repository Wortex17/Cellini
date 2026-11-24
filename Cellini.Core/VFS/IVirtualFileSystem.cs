using Cellini.Core.Paths;

namespace Cellini.Core.VFS;

/// <summary>
/// The virtual file system the core graph is built on. Lists folders and watches them for changes, addressed by <c>vfs://</c> paths.
/// </summary>
/// <remarks>
/// Meant to be shared by every component that needs file data, eg. the structural <see cref="VFSNodeProvider"/> and a music component,
/// so they share listings and watchers instead of each going to the disk.
/// Folders are addressed by <c>vfs://</c> paths without Facet steps, see <see cref="VFSPaths"/>.
/// The root lists the drives on Windows and is <c>/</c> on Linux.
/// All members are thread safe.
/// </remarks>
public interface IVirtualFileSystem
{
    /// <summary>
    /// Lists the entries of the folder at <paramref name="folderPath"/>.
    /// </summary>
    /// <remarks>
    /// Concurrent calls for the same folder share one read. Cancelling one call only cancels the read once no other call waits for it.
    /// While the folder is watched via <see cref="Watch"/>, the listing is cached until the next change. Unwatched folders are read anew on every call.
    /// </remarks>
    /// <exception cref="ArgumentException">When <paramref name="folderPath"/> is no <c>vfs://</c> path or has Facet steps.</exception>
    /// <exception cref="IOException">When the folder does not exist or cannot be read. Other IO exceptions, eg. <see cref="UnauthorizedAccessException"/>, pass through as well.</exception>
    Task<IReadOnlyList<VFSEntry>> ListAsync(NodePath folderPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Looks up the entry named <paramref name="name"/> in the folder at <paramref name="folderPath"/>, without listing the folder if possible.
    /// </summary>
    /// <remarks>
    /// Matches case-insensitively where the file system does, ie. on Windows, and returns the actual casing.
    /// Answered from the cached listing if the folder is watched.
    /// </remarks>
    /// <returns>The entry, or <c>null</c> if there is none</returns>
    /// <exception cref="ArgumentException">When <paramref name="folderPath"/> is no <c>vfs://</c> path or has Facet steps.</exception>
    Task<VFSEntry?> GetEntryAsync(NodePath folderPath, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts watching the folder at <paramref name="folderPath"/> for changes of its direct entries, until the returned subscription is disposed.
    /// </summary>
    /// <remarks>
    /// Subscriptions on the same folder share one watcher. The Windows root watches drives arriving and leaving.
    /// <paramref name="handleChange"/> is called on a background thread, never synchronously within this call. It should return quickly.
    /// Folders that cannot be watched, eg. vanished ones or some network shares, never report changes. That is logged, not thrown.
    /// Cheap and non-blocking, so it may be called under a lock.
    /// </remarks>
    /// <exception cref="ArgumentException">When <paramref name="folderPath"/> is no <c>vfs://</c> path or has Facet steps.</exception>
    IDisposable Watch(NodePath folderPath, Action<VFSChange> handleChange);
}
