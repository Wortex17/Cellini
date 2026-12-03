namespace Cellini.Core.VFS.Watching;

/// <summary>
/// What a consumer asks to watch, see <see cref="IVirtualFileSystem.Subscribe"/>. Immutable.
/// </summary>
/// <param name="Path">The file or the folder to watch.</param>
/// <param name="Reason">Why it is watched, eg. for logs and the analytics of <see cref="IVirtualFileSystem.GetWatchers"/>.</param>
public sealed record VFSWatchRequest(VFSPath Path, VFSWatchTarget Target, VFSReason Reason)
{
    /// <returns>
    /// For a folder: a simple expression on the names of its direct entries, eg. <c>*.mp3</c>, so only matching changes are reported.
    /// <c>null</c> for all entries. Matched case-insensitively where the file system does, ie. on Windows.
    /// </returns>
    public string? Filter { get; init; }

    public VFSWatchPriority Priority { get; init; } = VFSWatchPriority.Normal;

    /// <returns>
    /// For a file: whether the subscription follows the file when it is renamed within its folder, eg. from <c>01.mp3</c> to <c>01 - Intro.mp3</c>.
    /// A move to another folder is reported as a delete, so it is not followed.
    /// </returns>
    public bool IsFollowing { get; init; }

    /// <returns>A request for the direct entries of the folder at <paramref name="path"/></returns>
    public static VFSWatchRequest ForFolder(VFSPath path, VFSReason reason) => new(path, VFSWatchTarget.Folder, reason);

    /// <returns>A request for the file at <paramref name="path"/></returns>
    public static VFSWatchRequest ForFile(VFSPath path, VFSReason reason) => new(path, VFSWatchTarget.File, reason);
}
