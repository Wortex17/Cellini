namespace Cellini.Core.VFS;

public enum VFSChangeKind
{
    Created,
    Deleted,
    /// <summary>
    /// Content or metadata of an entry changed, eg. its size, write time or attributes.
    /// </summary>
    Changed,
    Renamed,
    /// <summary>
    /// Something in the folder changed, but it is not known what, eg. after a watcher buffer overflow or failure.
    /// Subscribers should re-read the whole folder.
    /// </summary>
    Unknown,
}
