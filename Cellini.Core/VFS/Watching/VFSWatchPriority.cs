namespace Cellini.Core.VFS.Watching;

/// <summary>
/// How important a subscription is. A watcher takes the highest priority of the subscriptions it serves.
/// At the capacity limit, the watchers of the lowest priority go dormant first, see design/VFS.md, "Priority and states".
/// </summary>
public enum VFSWatchPriority
{
    Low,
    Normal,
    High,
}
