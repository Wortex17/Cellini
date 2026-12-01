using System.IO.Abstractions;
using Cellini.Core.Paths;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.VFS;

/// <summary>
/// <see cref="IVirtualFileSystem"/> over an <see cref="IFileSystem"/>, ie. the local file system or an in-memory one in tests.
/// </summary>
/// <remarks>
/// Keeps state only for folders that are being read or watched: the shared read, the watcher and the cached listing.
/// Folders without either are forgotten, so nothing can go stale unnoticed.
/// </remarks>
public sealed class VirtualFileSystem : IVirtualFileSystem, IDisposable
{
    /// <param name="drivePollInterval">How often the Windows root checks for drives arriving and leaving while it is watched. Defaults to 2s.</param>
    /// <param name="timeProvider">Drives the drive polling. Defaults to <see cref="TimeProvider.System"/>.</param>
    public VirtualFileSystem(IFileSystem fileSystem, ILogger<VirtualFileSystem> logger, TimeSpan? drivePollInterval = null, TimeProvider? timeProvider = null)
    {
        _fileSystem = fileSystem;
        _logger = logger;
        _drivePollInterval = drivePollInterval ?? TimeSpan.FromSeconds(2);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _tracker = new VFSOperationTracker(logger, _timeProvider);
        _logger.LogDebug("Created the VFS over {FileSystem}", fileSystem.GetType().Name);
    }

    public async Task<IReadOnlyList<VFSEntry>> ListAsync(NodePath folderPath, CancellationToken cancellationToken = default)
    {
        var nativePath = ToNativeFolderPath(folderPath);
        ListingRead read;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            var folder = GetOrAddFolder(folderPath, nativePath);
            if (folder.CachedListing is { } cachedListing)
            {
                _logger.LogTrace("Listed {FolderPath} from the cache", folderPath);
                return cachedListing;
            }

            if (folder.PendingRead is null)
                folder.PendingRead = StartRead(folder);
            else
                _logger.LogTrace("Joined the pending read of {FolderPath}", folderPath);
            read = folder.PendingRead;
            read.WaiterCount++;
        }

        try
        {
            return await read.ListingTask.WaitAsync(cancellationToken);
        }
        finally
        {
            LeaveRead(read);
        }
    }

    public Task<VFSEntry?> GetEntryAsync(NodePath folderPath, string name, CancellationToken cancellationToken = default)
    {
        var nativePath = ToNativeFolderPath(folderPath);
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (_foldersByPath.GetValueOrDefault(folderPath)?.CachedListing is { } cachedListing)
                return Task.FromResult(cachedListing.FirstOrDefault(entry => string.Equals(entry.Name, name, NameComparison)));
        }
        return Task.Run(() => LookUpEntry(nativePath, name), cancellationToken);
    }

    public IDisposable Watch(NodePath folderPath, Action<VFSChange> handleChange)
    {
        var nativePath = ToNativeFolderPath(folderPath);
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            var folder = GetOrAddFolder(folderPath, nativePath);
            var subscription = new WatchSubscription(this, folder, handleChange);
            folder.Subscriptions.Add(subscription);
            if (folder.Subscriptions.Count == 1)
                StartWatching(folder);
            return subscription;
        }
    }

    public Task<IReadOnlyList<VFSEntry>> ListAsync(VFSPath folderPath, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        var nativePath = ToNativeFolderPath(folderPath);
        return RunTrackedAsync(VFSOperationKind.List, folderPath, options.Reason, token => ReadEntries(nativePath, token), _ => null, cancellationToken);
    }

    public Task<VFSEntry?> GetEntryAsync(VFSPath path, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        if (path.Parent is not { } folderPath)
            return Task.FromResult<VFSEntry?>(null);
        var folderNativePath = ToNativeFolderPath(folderPath);
        return RunTrackedAsync(VFSOperationKind.GetEntry, path, options.Reason, _ => LookUpEntry(folderNativePath, path.Name!), _ => null, cancellationToken);
    }

    public Task<ReadOnlyMemory<byte>> ReadHeaderAsync(VFSPath filePath, int size, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        var nativePath = ToNativeFilePath(filePath);
        return RunTrackedAsync(VFSOperationKind.ReadHeader, filePath, options.Reason, token => ReadHeader(nativePath, size, token), header => header.Length, cancellationToken);
    }

    public async Task<Stream> OpenReadAsync(VFSPath filePath, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        var nativePath = ToNativeFilePath(filePath);
        var operation = _tracker.Start(VFSOperationKind.OpenRead, filePath, options.Reason);
        try
        {
            var stream = await Task.Run(() => _fileSystem.File.OpenRead(nativePath), cancellationToken);
            // The operation stays ongoing until the caller disposes the stream
            return new TrackedReadStream(stream, operation);
        }
        catch (Exception exception)
        {
            operation.Fail(exception);
            throw;
        }
    }

    public IDisposable Watch(VFSPath folderPath, Action<VFSChange> handleChange)
    {
        if (folderPath.Authority.Length > 0)
            throw new ArgumentException($"'{folderPath}' is on a network share, which cannot be watched yet.", nameof(folderPath));
        return Watch(new NodePath(VFSPaths.Scheme, "", [.. folderPath.Segments.Select(name => new NodePathSegment(name))]), handleChange);
    }

    public VFSReader CreateReader(VFSReason reason) => new(this, reason);

    public CachingVFSReader CreateCachingReader(VFSReason reason) => new(this, reason, _tracker);

    public IReadOnlyList<VFSOperation> GetOngoingOperations() => _tracker.GetOngoingOperations();

    /// <summary>
    /// Stops all watchers. Subscriptions stay valid to dispose, but report no more changes.
    /// </summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed)
                return;
            _isDisposed = true;
            foreach (var folder in _foldersByPath.Values)
            {
                StopWatching(folder);
                folder.Subscriptions.Clear();
            }
            _foldersByPath.Clear();
        }
        _logger.LogDebug("Disposed the VFS");
    }

    /// <returns>The native path, or <c>null</c> for the Windows root, which lists the drives</returns>
    private static string? ToNativeFolderPath(VFSPath folderPath)
    {
        if (OperatingSystem.IsWindows() && folderPath == VFSPath.Root)
            return null;
        return folderPath.ToNativePath()
            ?? throw new ArgumentException($"'{folderPath}' has no native folder path on this system. Hosts without a share cannot be listed.", nameof(folderPath));
    }

    private static string ToNativeFilePath(VFSPath filePath)
    {
        return (filePath.IsRoot ? null : filePath.ToNativePath())
            ?? throw new ArgumentException($"'{filePath}' has no native file path on this system.", nameof(filePath));
    }

    private async Task<T> RunTrackedAsync<T>(VFSOperationKind kind, VFSPath path, VFSReason? reason, Func<CancellationToken, T> read, Func<T, long?> measure, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        var operation = _tracker.Start(kind, path, reason);
        try
        {
            var result = await Task.Run(() => read(cancellationToken), cancellationToken);
            operation.End(measure(result));
            return result;
        }
        catch (Exception exception)
        {
            operation.Fail(exception);
            throw;
        }
    }

    private ReadOnlyMemory<byte> ReadHeader(string nativePath, int size, CancellationToken cancellationToken)
    {
        var buffer = new byte[size];
        using var stream = _fileSystem.File.OpenRead(nativePath);
        var readCount = 0;
        while (readCount < size)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunkCount = stream.Read(buffer, readCount, size - readCount);
            if (chunkCount == 0)
                break;
            readCount += chunkCount;
        }
        return buffer.AsMemory(0, readCount);
    }

    /// <returns>The native path, or <c>null</c> for the Windows root, which lists the drives</returns>
    private static string? ToNativeFolderPath(NodePath folderPath)
    {
        if (OperatingSystem.IsWindows() && folderPath.Scheme == VFSPaths.Scheme && folderPath.Authority.Length == 0 && folderPath.IsRoot)
            return null;
        return VFSPaths.ToNativePath(folderPath)
            ?? throw new ArgumentException($"'{folderPath}' is no folder of the VFS. Expected a '{VFSPaths.Scheme}:///' path without authority and Facet steps.", nameof(folderPath));
    }

    /// <remarks>Must be called under the lock.</remarks>
    private FolderState GetOrAddFolder(NodePath folderPath, string? nativePath)
    {
        if (!_foldersByPath.TryGetValue(folderPath, out var folder))
        {
            folder = new FolderState(folderPath, nativePath);
            _foldersByPath.Add(folderPath, folder);
        }
        return folder;
    }

    /// <remarks>Must be called under the lock.</remarks>
    private void ForgetFolderIfUnused(FolderState folder)
    {
        if (folder.Subscriptions.Count == 0 && folder.PendingRead is null && _foldersByPath.GetValueOrDefault(folder.Path) == folder)
            _foldersByPath.Remove(folder.Path);
    }

    /// <summary>
    /// Drops the cached listing and makes reads that are still running unable to cache their possibly outdated result.
    /// </summary>
    /// <remarks>Must be called under the lock.</remarks>
    private static void InvalidateListing(FolderState folder)
    {
        folder.Version++;
        folder.CachedListing = null;
        // Callers waiting already keep their read; new callers start a fresh one
        folder.PendingRead = null;
    }

    /// <remarks>Must be called under the lock.</remarks>
    private ListingRead StartRead(FolderState folder)
    {
        var read = new ListingRead(folder, folder.Version);
        var cancellationToken = read.Cancellation.Token;
        read.ListingTask = Task.Run(() => ReadListing(folder.Path, folder.NativePath, cancellationToken), cancellationToken);
        _ = read.ListingTask.ContinueWith(_ => CompleteRead(read), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        return read;
    }

    private void CompleteRead(ListingRead read)
    {
        lock (_lock)
        {
            var folder = read.Folder;
            if (folder.PendingRead == read)
                folder.PendingRead = null;
            // Only watched folders learn about changes, so only their listings may be kept
            if (read.ListingTask.IsCompletedSuccessfully && folder.Version == read.Version && folder.Subscriptions.Count > 0 && !_isDisposed)
                folder.CachedListing = read.ListingTask.Result;
            ForgetFolderIfUnused(folder);
        }
    }

    private void LeaveRead(ListingRead read)
    {
        var isCancelling = false;
        lock (_lock)
        {
            if (--read.WaiterCount == 0 && !read.ListingTask.IsCompleted)
            {
                // Nobody waits for the read anymore
                isCancelling = true;
                if (read.Folder.PendingRead == read)
                    read.Folder.PendingRead = null;
                ForgetFolderIfUnused(read.Folder);
            }
        }
        // Cancel outside the lock, as cancellation runs callbacks synchronously.
        // The source is never disposed, as it has no timer and could be cancelled here after the read completed.
        if (isCancelling)
            read.Cancellation.Cancel();
    }

    private IReadOnlyList<VFSEntry> ReadListing(NodePath folderPath, string? nativePath, CancellationToken cancellationToken)
    {
        var entries = ReadEntries(nativePath, cancellationToken);
        _logger.LogDebug("Read {EntryCount} entries of {FolderPath}", entries.Count, folderPath);
        return entries;
    }

    /// <param name="nativePath">The folder, or <c>null</c> for the Windows root, which lists the drives.</param>
    private IReadOnlyList<VFSEntry> ReadEntries(string? nativePath, CancellationToken cancellationToken)
    {
        if (nativePath is null)
            return [.. _fileSystem.DriveInfo.GetDrives().Select(DescribeDrive)];

        var entries = new List<VFSEntry>();
        foreach (var info in _fileSystem.DirectoryInfo.New(nativePath).EnumerateFileSystemInfos("*", _enumerationOptions))
        {
            cancellationToken.ThrowIfCancellationRequested();
            entries.Add(Describe(info));
        }
        return entries;
    }

    private VFSEntry? LookUpEntry(string? folderNativePath, string name)
    {
        // Separators and dot segments would address another folder than the given one
        if (name.Length == 0 || name is "." or ".." || name.Contains('/') || (OperatingSystem.IsWindows() && name.Contains('\\')))
            return null;

        if (folderNativePath is null)
        {
            var drive = _fileSystem.DriveInfo.GetDrives().FirstOrDefault(drive => string.Equals(GetDriveName(drive.Name), name, StringComparison.OrdinalIgnoreCase));
            return drive is null ? null : DescribeDrive(drive);
        }

        if (OperatingSystem.IsWindows())
        {
            // Names cannot contain wildcards on Windows, so a wildcard in the name cannot denote an entry
            if (name.IndexOfAny(['*', '?']) >= 0)
                return null;
            // Enumerate with the name as pattern to get the actual casing; a plain FileInfo would keep the given casing
            var info = _fileSystem.DirectoryInfo.New(folderNativePath).EnumerateFileSystemInfos(name, _enumerationOptions).FirstOrDefault();
            return info is null ? null : Describe(info);
        }

        var entryPath = _fileSystem.Path.Join(folderNativePath, name);
        if (_fileSystem.Directory.Exists(entryPath))
            return Describe(_fileSystem.DirectoryInfo.New(entryPath));
        return _fileSystem.File.Exists(entryPath) ? Describe(_fileSystem.FileInfo.New(entryPath)) : null;
    }

    /// <remarks>Must be called under the lock.</remarks>
    private void StartWatching(FolderState folder)
    {
        // Reads started before watching may miss changes, so they must not be cached
        InvalidateListing(folder);

        if (folder.NativePath is null)
        {
            try
            {
                folder.KnownDriveNames = ReadDriveNames();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogDebug("Cannot read the drives to watch them: {ErrorMessage}", exception.Message);
            }
            folder.DrivePollTimer = _timeProvider.CreateTimer(_ => PollDrives(folder), null, _drivePollInterval, _drivePollInterval);
            _logger.LogTrace("Started watching the drives every {DrivePollInterval}", _drivePollInterval);
            return;
        }

        IFileSystemWatcher watcher;
        try
        {
            // Note that Linux inotify watches are limited (fs.inotify.max_user_watches), another reason to only watch what is needed
            watcher = _fileSystem.FileSystemWatcher.New(folder.NativePath);
            watcher.IncludeSubdirectories = false;
            watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes;
            watcher.Created += (_, e) => HandleWatcherChange(folder, watcher, VFSChangeKind.Created, e.Name, null);
            watcher.Deleted += (_, e) => HandleWatcherChange(folder, watcher, VFSChangeKind.Deleted, e.Name, null);
            watcher.Changed += (_, e) => HandleWatcherChange(folder, watcher, VFSChangeKind.Changed, e.Name, null);
            watcher.Renamed += (_, e) => HandleWatcherChange(folder, watcher, VFSChangeKind.Renamed, e.Name, e.OldName);
            // Buffer overflow or the folder vanished: we no longer know what changed
            watcher.Error += (_, e) =>
            {
                _logger.LogDebug("Watching {FolderPath} failed, reporting an unknown change: {ErrorMessage}", folder.Path, e.GetException().Message);
                HandleWatcherChange(folder, watcher, VFSChangeKind.Unknown, null, null);
            };
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // Not watchable (vanished, inaccessible, unsupported network share); listings are read anew on every call then
            _logger.LogDebug("Cannot watch {FolderPath} for changes: {ErrorMessage}", folder.Path, exception.Message);
            return;
        }
        folder.Watcher = watcher;
        _logger.LogTrace("Started watching {FolderPath}", folder.Path);
    }

    /// <remarks>Must be called under the lock.</remarks>
    private void StopWatching(FolderState folder)
    {
        InvalidateListing(folder);
        if (folder.Watcher is { } watcher)
        {
            folder.Watcher = null;
            watcher.Dispose();
            _logger.LogTrace("Stopped watching {FolderPath}", folder.Path);
        }
        if (folder.DrivePollTimer is { } timer)
        {
            folder.DrivePollTimer = null;
            timer.Dispose();
            _logger.LogTrace("Stopped watching the drives");
        }
    }

    private void Unwatch(WatchSubscription subscription)
    {
        lock (_lock)
        {
            var folder = subscription.Folder;
            if (!folder.Subscriptions.Remove(subscription))
                return;
            if (folder.Subscriptions.Count == 0)
            {
                StopWatching(folder);
                ForgetFolderIfUnused(folder);
            }
        }
    }

    private void HandleWatcherChange(FolderState folder, IFileSystemWatcher watcher, VFSChangeKind kind, string? name, string? oldName)
    {
        WatchSubscription[] subscriptions;
        lock (_lock)
        {
            // Events of a stopped watcher may still arrive
            if (folder.Watcher != watcher)
                return;
            InvalidateListing(folder);
            subscriptions = [.. folder.Subscriptions];
        }
        // A watcher only knows names relative to the watched folder, which are plain names without subdirectories
        var change = name is null && kind != VFSChangeKind.Unknown
            ? new VFSChange(folder.Path, VFSChangeKind.Unknown, null)
            : new VFSChange(folder.Path, kind, name, oldName);
        _logger.LogTrace("{ChangeKind} {EntryName} in {FolderPath}", change.Kind, change.Name, folder.Path);
        Notify(subscriptions, change);
    }

    private void PollDrives(FolderState folder)
    {
        HashSet<string> driveNames;
        try
        {
            driveNames = ReadDriveNames();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug("Cannot read the drives to check for changes: {ErrorMessage}", exception.Message);
            return;
        }

        List<VFSChange> changes;
        WatchSubscription[] subscriptions;
        lock (_lock)
        {
            if (folder.DrivePollTimer is null)
                return; // Stopped meanwhile
            changes =
            [
                .. driveNames.Except(folder.KnownDriveNames).Select(driveName => new VFSChange(folder.Path, VFSChangeKind.Created, driveName)),
                .. folder.KnownDriveNames.Except(driveNames).Select(driveName => new VFSChange(folder.Path, VFSChangeKind.Deleted, driveName)),
            ];
            if (changes.Count == 0)
                return;
            folder.KnownDriveNames = driveNames;
            InvalidateListing(folder);
            subscriptions = [.. folder.Subscriptions];
        }

        foreach (var change in changes)
        {
            _logger.LogDebug(change.Kind == VFSChangeKind.Created ? "The drive {DriveName} arrived" : "The drive {DriveName} left", change.Name);
            Notify(subscriptions, change);
        }
    }

    private void Notify(WatchSubscription[] subscriptions, VFSChange change)
    {
        foreach (var subscription in subscriptions)
        {
            try
            {
                subscription.HandleChange(change);
            }
            catch (Exception exception)
            {
                // A failing subscriber must not keep the others from learning about the change
                _logger.LogWarning(exception, "A subscriber failed to handle the change {ChangeKind} {EntryName} in {FolderPath}", change.Kind, change.Name, change.FolderPath);
            }
        }
    }

    private HashSet<string> ReadDriveNames()
    {
        return new HashSet<string>(_fileSystem.DriveInfo.GetDrives().Select(drive => GetDriveName(drive.Name)), StringComparer.OrdinalIgnoreCase);
    }

    private static VFSEntry Describe(IFileSystemInfo info)
    {
        return new VFSEntry(info.Name, info is IDirectoryInfo ? VFSEntryKind.Directory : VFSEntryKind.File)
        {
            Size = info is IFileInfo fileInfo ? fileInfo.Length : null,
            ModifiedTime = info.LastWriteTime,
            Attributes = info.Attributes,
        };
    }

    private static VFSEntry DescribeDrive(IDriveInfo drive)
    {
        DriveType? driveType = null;
        string? volumeLabel = null;
        try
        {
            driveType = drive.DriveType;
            // Reading the label of a drive without medium fails, so only ask ready drives
            if (drive.IsReady)
                volumeLabel = drive.VolumeLabel;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Keep what is known so far
        }
        return new VFSEntry(GetDriveName(drive.Name), VFSEntryKind.Drive) { DriveType = driveType, VolumeLabel = volumeLabel };
    }

    private static string GetDriveName(string driveRoot) => driveRoot.TrimEnd('\\', '/').ToUpperInvariant();

    private sealed class FolderState(NodePath path, string? nativePath)
    {
        public NodePath Path { get; } = path;

        /// <returns>The native path, <c>null</c> for the Windows root</returns>
        public string? NativePath { get; } = nativePath;

        public List<WatchSubscription> Subscriptions { get; } = [];

        public IFileSystemWatcher? Watcher { get; set; }

        public ITimer? DrivePollTimer { get; set; }

        public HashSet<string> KnownDriveNames { get; set; } = [];

        /// <returns>The listing, kept only while watched and until the next change</returns>
        public IReadOnlyList<VFSEntry>? CachedListing { get; set; }

        /// <returns>The read new callers join, <c>null</c> if there is none or it may be outdated</returns>
        public ListingRead? PendingRead { get; set; }

        /// <returns>Counts invalidations, so reads can tell whether their result is still current</returns>
        public long Version { get; set; }
    }

    private sealed class ListingRead(FolderState folder, long version)
    {
        public FolderState Folder { get; } = folder;

        /// <returns>The <see cref="FolderState.Version"/> when the read started</returns>
        public long Version { get; } = version;

        public CancellationTokenSource Cancellation { get; } = new();

        public Task<IReadOnlyList<VFSEntry>> ListingTask { get; set; } = null!;

        public int WaiterCount { get; set; }
    }

    private sealed class WatchSubscription(VirtualFileSystem fileSystem, FolderState folder, Action<VFSChange> handleChange) : IDisposable
    {
        public FolderState Folder { get; } = folder;

        public Action<VFSChange> HandleChange { get; } = handleChange;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
                fileSystem.Unwatch(this);
        }

        private int _isDisposed;
    }

    private readonly IFileSystem _fileSystem;
    private readonly ILogger<VirtualFileSystem> _logger;
    private readonly TimeSpan _drivePollInterval;
    private readonly TimeProvider _timeProvider;
    private readonly VFSOperationTracker _tracker;
    private readonly Lock _lock = new();
    private readonly Dictionary<NodePath, FolderState> _foldersByPath = [];
    private bool _isDisposed;

    // Internal, so readers match names like the VFS does
    internal static readonly StringComparison NameComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    // Do not ignore inaccessible entries: that would also silently turn an inaccessible folder into an empty listing
    private static readonly EnumerationOptions _enumerationOptions = new() { IgnoreInaccessible = false, AttributesToSkip = 0, RecurseSubdirectories = false };
}
