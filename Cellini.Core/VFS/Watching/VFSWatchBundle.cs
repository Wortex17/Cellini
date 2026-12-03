namespace Cellini.Core.VFS.Watching;

/// <summary>
/// Several subscriptions with one handler for all their changes, disposed as one, eg. for a provider watching all files of an album.
/// </summary>
/// <remarks>
/// A convenience on top of subscriptions: the watchers still only see single subscriptions, and the states stay on them.
/// Thread safe.
/// </remarks>
public sealed class VFSWatchBundle(IVirtualFileSystem vfs, Action<VFSChange> handleChange) : IDisposable
{
    /// <returns>A snapshot of the subscriptions of the bundle</returns>
    public IReadOnlyList<IVFSWatchSubscription> Subscriptions
    {
        get
        {
            lock (_lock)
                return [.. _subscriptions];
        }
    }

    /// <summary>
    /// Subscribes to <paramref name="request"/>, reporting its changes to the handler of the bundle.
    /// </summary>
    /// <exception cref="ObjectDisposedException">When the bundle was disposed.</exception>
    public IVFSWatchSubscription Subscribe(VFSWatchRequest request)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            var subscription = vfs.Subscribe(request, handleChange);
            _subscriptions.Add(subscription);
            return subscription;
        }
    }

    /// <summary>
    /// Disposes every subscription of the bundle
    /// </summary>
    public void Dispose()
    {
        IVFSWatchSubscription[] subscriptions;
        lock (_lock)
        {
            if (_isDisposed)
                return;
            _isDisposed = true;
            subscriptions = [.. _subscriptions];
            _subscriptions.Clear();
        }
        foreach (var subscription in subscriptions)
            subscription.Dispose();
    }

    private readonly Lock _lock = new();
    private readonly List<IVFSWatchSubscription> _subscriptions = [];
    private bool _isDisposed;
}
