using System.Threading.Channels;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// The update loop of the graph: runs updates one after another, on a background task.
/// </summary>
/// <remarks>
/// Updates are synchronous and short. Waiting for providers happens outside, and their results are queued as new updates.
/// Callers awaiting an update never continue on the loop, so they cannot block it.
/// </remarks>
internal sealed class SerialUpdateQueue : IDisposable
{
    /// <returns>Whether the calling code runs inside an update.</returns>
    public static bool IsInUpdate => _isInUpdate;

    public SerialUpdateQueue()
    {
        // Never faults: every update catches its own exceptions
        _ = Task.Run(ProcessAsync);
    }

    /// <returns>A task that completes with the result once the update ran, or with its exception.</returns>
    /// <exception cref="ObjectDisposedException">When the queue was disposed.</exception>
    public Task<T> RunAsync<T>(Func<T> update)
    {
        var item = new UpdateItem<T>(update);
        if (!_channel.Writer.TryWrite(item))
            throw new ObjectDisposedException(nameof(SerialUpdateQueue));
        return item.Task;
    }

    public Task RunAsync(Action update) => RunAsync(() =>
    {
        update();
        return true;
    });

    /// <summary>
    /// Stops taking updates. Updates already queued still run.
    /// </summary>
    public void Dispose() => _channel.Writer.TryComplete();

    private async Task ProcessAsync()
    {
        await foreach (var item in _channel.Reader.ReadAllAsync())
        {
            _isInUpdate = true;
            try
            {
                item.Run();
            }
            finally
            {
                _isInUpdate = false;
            }
        }
    }

    private interface IUpdateItem
    {
        void Run();
    }

    private sealed class UpdateItem<T>(Func<T> update) : IUpdateItem
    {
        public Task<T> Task => _completion.Task;

        public void Run()
        {
            try
            {
                _completion.SetResult(update());
            }
            catch (Exception exception)
            {
                _completion.SetException(exception);
            }
        }

        private readonly TaskCompletionSource<T> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly Channel<IUpdateItem> _channel = Channel.CreateUnbounded<IUpdateItem>(new UnboundedChannelOptions { SingleReader = true });

    [ThreadStatic]
    private static bool _isInUpdate;
}
