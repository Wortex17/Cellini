namespace Cellini.Core.VFS.Watching;

/// <summary>
/// Keeps the current subscriptions, grouped by the folder each one needs watched. Not thread safe: <see cref="VFSWatching"/> calls it under its lock.
/// </summary>
internal sealed class VFSWatchSubscriptionRegistry
{
    /// <returns>The sequence number for the next subscription, so subscriptions can be ordered by age</returns>
    public long NextSequence() => ++_lastSequence;

    public void Add(VFSWatching.Subscription subscription)
    {
        if (!_subscriptionsByFolder.TryGetValue(subscription.FolderPath, out var subscriptions))
            _subscriptionsByFolder.Add(subscription.FolderPath, subscriptions = []);
        subscriptions.Add(subscription);
    }

    /// <returns>Whether it was registered</returns>
    public bool Remove(VFSWatching.Subscription subscription)
    {
        if (!_subscriptionsByFolder.TryGetValue(subscription.FolderPath, out var subscriptions) || !subscriptions.Remove(subscription))
            return false;
        if (subscriptions.Count == 0)
            _subscriptionsByFolder.Remove(subscription.FolderPath);
        return true;
    }

    /// <returns>The subscriptions on <paramref name="folderPath"/>, in the order they were added; none if there are none</returns>
    public IReadOnlyList<VFSWatching.Subscription> GetByFolder(VFSPath folderPath)
    {
        return _subscriptionsByFolder.TryGetValue(folderPath, out var subscriptions) ? subscriptions : [];
    }

    public void Clear() => _subscriptionsByFolder.Clear();

    private readonly Dictionary<VFSPath, List<VFSWatching.Subscription>> _subscriptionsByFolder = [];
    private long _lastSequence;
}
