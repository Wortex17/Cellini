namespace Cellini.Core.VFS.Watching;

/// <summary>
/// A request to watch a file or a folder, placed with <see cref="IVirtualFileSystem.Subscribe"/>. Disposing it ends it.
/// </summary>
/// <remarks>
/// Its handler is told about the changes that match it, on a background thread.
/// Changes may be missed while it is not <see cref="VFSWatchState.Awake"/>. When it wakes up again, it only raises <see cref="StateChanged"/>,
/// so its consumer decides what to read again. See design/VFS.md, "Watching".
/// </remarks>
public interface IVFSWatchSubscription : IDisposable
{
    VFSWatchRequest Request { get; }

    /// <returns>The path watched now. Differs from the request's path after a followed rename, see <see cref="VFSWatchRequest.IsFollowing"/>.</returns>
    VFSPath Path { get; }

    VFSWatchState State { get; }

    bool IsDisposed { get; }

    /// <summary>
    /// Raised on a background thread whenever <see cref="State"/> changes. Not raised for the state it starts in, so read <see cref="State"/> after subscribing.
    /// </summary>
    event EventHandler<VFSWatchStateChangedEventArgs>? StateChanged;
}

public sealed class VFSWatchStateChangedEventArgs(VFSWatchState state) : EventArgs
{
    public VFSWatchState State { get; } = state;
}
