namespace Cellini.Core.VFS;

/// <summary>
/// A reader that remembers its listings, entries and header reads for its lifetime, whose operations carry its <see cref="Reason"/>.
/// </summary>
/// <remarks>
/// Created by <see cref="IVirtualFileSystem.CreateCachingReader"/>. Shallow and meant to be passed around, eg. to every provider of one discovery pass.
/// Takes a snapshot: what it read once stays as it is until it is disposed, even if the file changes. <see cref="VFSReadOptions.SkipCache"/> reads again and replaces the cached result.
/// Concurrent calls for the same data share one read. Failed reads are not cached.
/// Entries are answered from a cached listing of their folder if there is one.
/// A header read of a bigger size than cached reads again and extends the cache. Streams from <see cref="OpenReadAsync"/> pass through uncached.
/// Thread safe. Disposing drops the caches and cancels the reads in progress.
/// </remarks>
public sealed class CachingVFSReader : IVFSReader, IDisposable
{
    /// <returns>The reasoning scope of this reader. Reasons given per call are appended to it.</returns>
    public VFSReason Reason { get; }

    internal CachingVFSReader(IVFSReader source, VFSReason reason, VFSOperationTracker tracker)
    {
        _source = source;
        Reason = reason;
        _tracker = tracker;
    }

    public Task<IReadOnlyList<VFSEntry>> ListAsync(VFSPath folderPath, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        Task<IReadOnlyList<VFSEntry>> listing;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (options.SkipCache || !_listings.TryGetValue(folderPath, out listing!) || HasFailed(listing))
            {
                listing = _source.ListAsync(folderPath, WithReason(options), _cancellation.Token);
                Cache(_listings, folderPath, listing, listing);
            }
            else
            {
                _tracker.HandleCacheHit(VFSOperationKind.List, folderPath, WithReason(options).Reason);
            }
        }
        return listing.WaitAsync(cancellationToken);
    }

    public async Task<VFSEntry?> GetEntryAsync(VFSPath path, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        Task<VFSEntry?> entry;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            // Answer from a listing of the folder, once it has been read
            if (!options.SkipCache && path.Parent is { } folderPath && _listings.TryGetValue(folderPath, out var listing) && listing.IsCompletedSuccessfully)
            {
                _tracker.HandleCacheHit(VFSOperationKind.GetEntry, path, WithReason(options).Reason);
                return listing.Result.FirstOrDefault(listedEntry => string.Equals(listedEntry.Name, path.Name, VirtualFileSystem.NameComparison));
            }

            if (options.SkipCache || !_entries.TryGetValue(path, out entry!) || HasFailed(entry))
            {
                entry = _source.GetEntryAsync(path, WithReason(options), _cancellation.Token);
                Cache(_entries, path, entry, entry);
            }
            else
            {
                _tracker.HandleCacheHit(VFSOperationKind.GetEntry, path, WithReason(options).Reason);
            }
        }
        return await entry.WaitAsync(cancellationToken);
    }

    public async Task<ReadOnlyMemory<byte>> ReadHeaderAsync(VFSPath filePath, int size, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        HeaderRead header;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (options.SkipCache || !_headers.TryGetValue(filePath, out header!) || HasFailed(header.Data) || !header.Covers(size))
            {
                header = new HeaderRead(_source.ReadHeaderAsync(filePath, size, WithReason(options), _cancellation.Token), size);
                Cache(_headers, filePath, header, header.Data);
            }
            else
            {
                _tracker.HandleCacheHit(VFSOperationKind.ReadHeader, filePath, WithReason(options).Reason);
            }
        }

        var bytes = await header.Data.WaitAsync(cancellationToken);
        return bytes.Length > size ? bytes[..size] : bytes;
    }

    public Task<Stream> OpenReadAsync(VFSPath filePath, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return _source.OpenReadAsync(filePath, WithReason(options), cancellationToken);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed)
                return;
            _isDisposed = true;
            _listings.Clear();
            _entries.Clear();
            _headers.Clear();
        }
        _cancellation.Cancel();
        _cancellation.Dispose();
    }

    private VFSReadOptions WithReason(VFSReadOptions options) => options with { Reason = Reason.Append(options.Reason) };

    /// <remarks>
    /// Failed reads are removed by a continuation, which may not have run yet, so lookups check as well.
    /// </remarks>
    private static bool HasFailed(Task read) => read.IsFaulted || read.IsCanceled;

    /// <summary>
    /// Caches a shared read under <paramref name="key"/>, until it fails.
    /// </summary>
    /// <remarks>
    /// Must be called under the lock. Reads run with the token of the reader, not of a single caller, as others may share them.
    /// </remarks>
    private void Cache<TCached, TResult>(Dictionary<VFSPath, TCached> cache, VFSPath key, TCached cached, Task<TResult> read)
    {
        cache[key] = cached;
        _ = ForgetIfFailedAsync(cache, key, cached, read);
    }

    private async Task ForgetIfFailedAsync<TCached, TResult>(Dictionary<VFSPath, TCached> cache, VFSPath key, TCached cached, Task<TResult> read)
    {
        try
        {
            await read;
        }
        catch
        {
            // Failed reads are not cached, so the next call tries again. Callers get the exception from the read itself.
            lock (_lock)
            {
                if (cache.TryGetValue(key, out var current) && EqualityComparer<TCached>.Default.Equals(current, cached))
                    cache.Remove(key);
            }
        }
    }

    /// <summary>
    /// A cached header read of up to <see cref="RequestedSize"/> bytes.
    /// </summary>
    private sealed record HeaderRead(Task<ReadOnlyMemory<byte>> Data, int RequestedSize)
    {
        /// <returns>Whether this read answers a request for <paramref name="size"/> bytes: it read at least as many, or the whole file.</returns>
        public bool Covers(int size)
        {
            if (size <= RequestedSize)
                return true;
            // A read that ended before its requested size reached the end of the file, so a bigger request would get nothing more
            return Data.IsCompletedSuccessfully && Data.Result.Length < RequestedSize;
        }
    }

    private readonly IVFSReader _source;
    private readonly VFSOperationTracker _tracker;
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _cancellation = new();
    private readonly Dictionary<VFSPath, Task<IReadOnlyList<VFSEntry>>> _listings = [];
    private readonly Dictionary<VFSPath, Task<VFSEntry?>> _entries = [];
    private readonly Dictionary<VFSPath, HeaderRead> _headers = [];
    private bool _isDisposed;
}
