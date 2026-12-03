using System.IO.Abstractions;
using Cellini.Core.VFS.Watching;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.VFS;

/// <summary>
/// <see cref="IVirtualFileSystem"/> over an <see cref="IFileSystem"/>, ie. the local file system or an in-memory one in tests.
/// </summary>
/// <remarks>
/// Reads are never cached here, see <see cref="CachingVFSReader"/> for that. Watching is done by subscriptions, see <see cref="Subscribe"/>.
/// </remarks>
public sealed class VirtualFileSystem : IVirtualFileSystem, IDisposable
{
    /// <param name="drivePollInterval">How often the Windows root checks for drives arriving and leaving while it is watched. Defaults to 2s.</param>
    /// <param name="timeProvider">Drives the drive polling. Defaults to <see cref="TimeProvider.System"/>.</param>
    /// <param name="watchOptions">How much may be watched at once. Defaults to <see cref="VFSWatchOptions.CreateDefault"/>.</param>
    public VirtualFileSystem(IFileSystem fileSystem, ILogger<VirtualFileSystem> logger, TimeSpan? drivePollInterval = null, TimeProvider? timeProvider = null,
        VFSWatchOptions? watchOptions = null)
    {
        _fileSystem = fileSystem;
        _logger = logger;
        var resolvedTimeProvider = timeProvider ?? TimeProvider.System;
        _tracker = new VFSOperationTracker(logger, resolvedTimeProvider);
        watchOptions ??= VFSWatchOptions.CreateDefault(fileSystem);
        _watching = new VFSWatching(fileSystem, logger, resolvedTimeProvider, drivePollInterval ?? TimeSpan.FromSeconds(2), watchOptions);
        _logger.LogDebug("Created the VFS over {FileSystem}, watching at most {MaxWatcherCount} folders", fileSystem.GetType().Name, watchOptions.MaxWatcherCount);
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
        return Subscribe(VFSWatchRequest.ForFolder(folderPath, new VFSReason("watch", folderPath.ToString())), handleChange);
    }

    public IVFSWatchSubscription Subscribe(VFSWatchRequest request, Action<VFSChange> handleChange) => _watching.Subscribe(request, handleChange);

    public IReadOnlyList<VFSWatcherInfo> GetWatchers() => _watching.GetWatchers();

    public VFSReader CreateReader(VFSReason reason) => new(this, reason);

    public CachingVFSReader CreateCachingReader(VFSReason reason) => new(this, reason, _tracker);

    public IReadOnlyList<VFSOperation> GetOngoingOperations() => _tracker.GetOngoingOperations();

    /// <summary>
    /// Stops all watchers. Subscriptions stay valid to dispose, but report no more changes.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
            return;
        _watching.Dispose();
        _logger.LogDebug("Disposed the VFS");
    }

    /// <returns>The native path, or <c>null</c> for the Windows root, which lists the drives</returns>
    /// <exception cref="ArgumentException">When <paramref name="folderPath"/> has no native path on this system, eg. a host without a share.</exception>
    internal static string? ToNativeFolderPath(VFSPath folderPath)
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
        ObjectDisposedException.ThrowIf(_isDisposed != 0, this);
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

    internal static string GetDriveName(string driveRoot) => driveRoot.TrimEnd('\\', '/').ToUpperInvariant();

    private readonly IFileSystem _fileSystem;
    private readonly ILogger<VirtualFileSystem> _logger;
    private readonly VFSOperationTracker _tracker;
    private readonly VFSWatching _watching;
    private int _isDisposed;

    // Internal, so readers match names like the VFS does
    internal static readonly StringComparison NameComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    // Do not ignore inaccessible entries: that would also silently turn an inaccessible folder into an empty listing
    private static readonly EnumerationOptions _enumerationOptions = new() { IgnoreInaccessible = false, AttributesToSkip = 0, RecurseSubdirectories = false };
}
