namespace Cellini.Core.VFS.Watching;

/// <summary>
/// A watcher of the VFS with the subscriptions it serves, for analytics, see <see cref="IVirtualFileSystem.GetWatchers"/>. A snapshot.
/// </summary>
/// <param name="FolderPath">The folder the watcher watches, the direct entries only.</param>
/// <param name="Priority">The highest priority of its subscriptions.</param>
public sealed record VFSWatcherInfo(VFSPath FolderPath, VFSWatchState State, VFSWatchPriority Priority, IReadOnlyList<VFSWatchSubscriptionInfo> Subscriptions);

/// <summary>
/// A subscription as listed in <see cref="VFSWatcherInfo"/>. A snapshot.
/// </summary>
/// <param name="Path">The path watched now, see <see cref="IVFSWatchSubscription.Path"/>.</param>
public sealed record VFSWatchSubscriptionInfo(VFSPath Path, VFSWatchTarget Target, string? Filter, VFSWatchPriority Priority, VFSReason Reason);
