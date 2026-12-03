namespace Cellini.Core.VFS.Watching;

/// <summary>
/// Whether a subscription currently learns about changes.
/// </summary>
public enum VFSWatchState
{
    /// <summary>Its watcher is running, so it is told about matching changes.</summary>
    Awake,
    /// <summary>Its watcher was stopped to stay within the capacity. It may miss changes until it is awake again.</summary>
    Dormant,
    /// <summary>Its path cannot be watched, eg. a network share or a folder that does not exist. Stays so until it is disposed.</summary>
    Unavailable,
}
