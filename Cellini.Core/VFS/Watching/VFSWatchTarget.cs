namespace Cellini.Core.VFS.Watching;

/// <summary>
/// What a subscription watches.
/// </summary>
public enum VFSWatchTarget
{
    /// <summary>One file, or any other entry, by its path. Its folder is watched.</summary>
    File,
    /// <summary>The direct entries of one folder, optionally filtered by name. Never the whole tree below it.</summary>
    Folder,
}
