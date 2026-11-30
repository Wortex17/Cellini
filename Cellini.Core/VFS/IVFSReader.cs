namespace Cellini.Core.VFS;

/// <summary>
/// The subset of the VFS API that is available for reading: listings, entries, file headers and file contents.
/// </summary>
/// <remarks>
/// Implemented by the VFS itself and by the readers it creates, so a consumer, eg. a facet provider, can take either.
/// See <see cref="VFSReader"/> for a plain reader and <see cref="CachingVFSReader"/> for one that remembers its results.
/// All members are thread safe.
/// </remarks>
public interface IVFSReader
{
    /// <summary>
    /// Lists the entries of the folder at <paramref name="folderPath"/>.
    /// </summary>
    /// <remarks>
    /// The local root lists the drives on Windows and is <c>/</c> on Linux.
    /// </remarks>
    /// <exception cref="ArgumentException">When <paramref name="folderPath"/> has no native path on this system, eg. a host without a share.</exception>
    /// <exception cref="IOException">When the folder does not exist or cannot be read. Other IO exceptions, eg. <see cref="UnauthorizedAccessException"/>, pass through as well.</exception>
    Task<IReadOnlyList<VFSEntry>> ListAsync(VFSPath folderPath, VFSReadOptions options = default, CancellationToken cancellationToken = default);

    /// <summary>
    /// Looks up the entry at <paramref name="path"/>, without listing its folder if possible.
    /// </summary>
    /// <remarks>
    /// Matches case-insensitively where the file system does, ie. on Windows, and returns the actual casing.
    /// </remarks>
    /// <returns>The entry, or <c>null</c> if there is none, eg. for a root.</returns>
    /// <exception cref="ArgumentException">When the folder of <paramref name="path"/> has no native path on this system.</exception>
    Task<VFSEntry?> GetEntryAsync(VFSPath path, VFSReadOptions options = default, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the first <paramref name="size"/> bytes of the file at <paramref name="filePath"/>, eg. to recognize its format or read its tags.
    /// </summary>
    /// <remarks>
    /// Meant for small reads of a few KB. Use <see cref="OpenReadAsync"/> for full contents.
    /// </remarks>
    /// <returns>The bytes read, shorter than <paramref name="size"/> if the file is.</returns>
    /// <exception cref="ArgumentOutOfRangeException">When <paramref name="size"/> is negative.</exception>
    /// <exception cref="IOException">When the file does not exist or cannot be read.</exception>
    Task<ReadOnlyMemory<byte>> ReadHeaderAsync(VFSPath filePath, int size, VFSReadOptions options = default, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the file at <paramref name="filePath"/> for reading, eg. to stream a video. Never cached.
    /// </summary>
    /// <remarks>
    /// The caller owns the stream and disposes it. The read counts as ongoing until then.
    /// </remarks>
    /// <exception cref="IOException">When the file does not exist or cannot be opened.</exception>
    Task<Stream> OpenReadAsync(VFSPath filePath, VFSReadOptions options = default, CancellationToken cancellationToken = default);
}
