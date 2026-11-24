namespace Cellini.Core.VFS;

/// <summary>
/// An entry of a <see cref="IVirtualFileSystem"/> folder listing: a file, a directory or a drive. Immutable.
/// </summary>
/// <param name="Name">The name within its folder, in its actual casing, eg. <c>a.txt</c>. Drives are named by their upper case letter, eg. <c>C:</c>.</param>
public sealed record VFSEntry(string Name, VFSEntryKind Kind)
{
    /// <returns>Whether the entry may contain further entries, ie. it is a directory or a drive</returns>
    public bool IsContainer => Kind is VFSEntryKind.Directory or VFSEntryKind.Drive;

    /// <returns>Length in bytes for files, <c>null</c> for directories and drives</returns>
    public long? Size { get; init; }

    /// <returns>The last write time, <c>null</c> for drives</returns>
    public DateTimeOffset? ModifiedTime { get; init; }

    /// <remarks>
    /// .NET reports dot files as <see cref="FileAttributes.Hidden"/> on Unix.
    /// Symbolic links and junctions carry <see cref="FileAttributes.ReparsePoint"/>.
    /// </remarks>
    public FileAttributes Attributes { get; init; }

    /// <returns>The drive type for drives, <c>null</c> otherwise</returns>
    public DriveType? DriveType { get; init; }

    /// <returns>The volume label for ready drives, <c>null</c> otherwise or if it could not be read</returns>
    public string? VolumeLabel { get; init; }
}
