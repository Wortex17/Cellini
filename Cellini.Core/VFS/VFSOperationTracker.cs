using Microsoft.Extensions.Logging;

namespace Cellini.Core.VFS;

/// <summary>
/// Tracks the ongoing reads of a VFS and logs them. Always on, so no operation that started earlier is missed.
/// </summary>
/// <remarks>
/// Keeps no records of finished operations yet. Records, counters or retention can be added in the hook methods
/// <see cref="HandleOperationStarted"/>, <see cref="HandleOperationEnded"/> and <see cref="HandleOperationFailed"/>,
/// which also do the logging. See design/VFS.md, "Logging and tracking".
/// </remarks>
internal sealed class VFSOperationTracker(ILogger logger, TimeProvider timeProvider)
{
    /// <returns>A handle the caller ends or fails exactly once. Ending it again does nothing.</returns>
    public TrackedOperation Start(VFSOperationKind kind, VFSPath path, VFSReason? reason)
    {
        var operation = new VFSOperation(Interlocked.Increment(ref _nextId), kind, path, reason ?? VFSReason.Unknown, timeProvider.GetUtcNow());
        lock (_lock)
            _ongoingOperations.Add(operation.Id, operation);
        HandleOperationStarted(operation);
        return new TrackedOperation(this, operation);
    }

    public IReadOnlyList<VFSOperation> GetOngoingOperations()
    {
        lock (_lock)
            return [.. _ongoingOperations.Values];
    }

    /// <summary>
    /// Logs a read a caching reader answered from its cache. It never becomes an ongoing operation.
    /// </summary>
    public void HandleCacheHit(VFSOperationKind kind, VFSPath path, VFSReason? reason)
    {
        logger.LogTrace("Answered {OperationKind} of {Path} from the cache, for {Reason}", kind, path, reason ?? VFSReason.Unknown);
    }

    private void HandleOperationStarted(VFSOperation operation)
    {
        logger.LogTrace("Started {OperationKind} #{OperationId} of {Path}, for {Reason}", operation.Kind, operation.Id, operation.Path, operation.Reason);
    }

    private void HandleOperationEnded(VFSOperation operation, long? byteCount)
    {
        logger.LogTrace("Ended {OperationKind} #{OperationId} of {Path} after {Duration} ms, {ByteCount} bytes",
            operation.Kind, operation.Id, operation.Path, GetDuration(operation).TotalMilliseconds, byteCount);
    }

    private void HandleOperationFailed(VFSOperation operation, Exception exception)
    {
        if (exception is OperationCanceledException)
        {
            logger.LogTrace("Cancelled {OperationKind} #{OperationId} of {Path} after {Duration} ms", operation.Kind, operation.Id, operation.Path, GetDuration(operation).TotalMilliseconds);
            return;
        }
        logger.LogWarning(exception, "Failed {OperationKind} #{OperationId} of {Path} after {Duration} ms, for {Reason}",
            operation.Kind, operation.Id, operation.Path, GetDuration(operation).TotalMilliseconds, operation.Reason);
    }

    private TimeSpan GetDuration(VFSOperation operation) => timeProvider.GetUtcNow() - operation.StartTime;

    /// <returns>Whether the operation was still ongoing, ie. this is the first end.</returns>
    private bool Remove(VFSOperation operation)
    {
        lock (_lock)
            return _ongoingOperations.Remove(operation.Id);
    }

    /// <summary>
    /// The handle of one ongoing operation.
    /// </summary>
    public sealed class TrackedOperation(VFSOperationTracker tracker, VFSOperation operation)
    {
        public VFSOperation Operation { get; } = operation;

        /// <param name="byteCount">The bytes read, if they are known, eg. for header reads and streams.</param>
        public void End(long? byteCount = null)
        {
            if (tracker.Remove(Operation))
                tracker.HandleOperationEnded(Operation, byteCount);
        }

        public void Fail(Exception exception)
        {
            if (tracker.Remove(Operation))
                tracker.HandleOperationFailed(Operation, exception);
        }
    }

    private readonly Lock _lock = new();
    private readonly Dictionary<long, VFSOperation> _ongoingOperations = [];
    private long _nextId;
}
