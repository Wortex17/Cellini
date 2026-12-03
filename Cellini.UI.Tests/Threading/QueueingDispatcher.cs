using System.Collections.Concurrent;
using Cellini.UI.Threading;

namespace Cellini.UI.Tests.Threading;

/// <summary>
/// Stands for the UI thread: the test says whether it is on it, and runs what was posted when it likes
/// </summary>
internal sealed class QueueingDispatcher : IUIDispatcher
{
    public bool HasAccess { get; set; }

    public bool HasQueued => !_queue.IsEmpty;

    public bool CheckAccess() => HasAccess;

    public void Post(Action action) => _queue.Enqueue(action);

    public void RunQueued()
    {
        while (_queue.TryDequeue(out var action))
            action();
    }

    // Posted to from any thread
    private readonly ConcurrentQueue<Action> _queue = [];
}
