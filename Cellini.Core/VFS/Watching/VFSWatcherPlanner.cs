namespace Cellini.Core.VFS.Watching;

/// <summary>
/// Decides which watchers may run, from the folders the subscriptions need watched. Holds no state.
/// </summary>
/// <remarks>
/// Kept apart from the subscriptions and the OS watchers, as design/VFS.md, "Subscriptions and watchers", asks.
/// Every folder gets one watcher. Unavailable folders never run and take no capacity.
/// The others run by priority, highest first, and among equal priorities by age, oldest first, up to the capacity. The rest are dormant.
/// Used by the VFS; public, so the rules can be checked and reused on their own.
/// </remarks>
public static class VFSWatcherPlanner
{
    /// <summary>
    /// A folder the subscriptions need watched.
    /// </summary>
    /// <param name="Priority">The highest priority of its subscriptions.</param>
    /// <param name="Age">The sequence number of its oldest subscription, lower is older.</param>
    /// <param name="IsUnavailable">Whether its watcher cannot run, eg. on a network share.</param>
    public sealed record Folder(VFSPath Path, VFSWatchPriority Priority, long Age, bool IsUnavailable);

    /// <returns>The paths of the folders whose watchers may run</returns>
    /// <exception cref="ArgumentOutOfRangeException">When <paramref name="maxWatcherCount"/> is negative.</exception>
    public static IReadOnlySet<VFSPath> SelectAwake(IEnumerable<Folder> folders, int maxWatcherCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxWatcherCount);
        return folders
            .Where(folder => !folder.IsUnavailable)
            .OrderByDescending(folder => folder.Priority)
            .ThenBy(folder => folder.Age)
            .Take(maxWatcherCount)
            .Select(folder => folder.Path)
            .ToHashSet();
    }
}
