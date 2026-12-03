using System.ComponentModel;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

namespace Cellini.Core.Tests.VFS;

/// <summary>
/// A <see cref="MockFileSystem"/> with watchers that tests fire by hand, and folder reads that can be counted and held back.
/// </summary>
/// <remarks>
/// <see cref="MockFileSystem"/> has no working watchers of its own, and changes to it raise no events.
/// </remarks>
internal sealed class TestFileSystem : IFileSystem
{
    /// <returns>A rooted native path for the platform, eg. <c>C:\a\b</c> on Windows and <c>/a/b</c> on Linux, for <c>a/b</c></returns>
    public static string NativePath(string relativePath) => MockUnixSupport.Path(@"C:\" + relativePath.Replace('/', '\\'));

    public MockFileSystem Mock { get; } = new();

    /// <returns>Watchers created so far, including disposed ones</returns>
    public List<TestFileSystemWatcher> Watchers { get; } = [];

    /// <summary>
    /// Native paths whose watchers fail to start, like a real watcher on a missing folder or an unsupported share
    /// </summary>
    public HashSet<string> FailingWatchPaths { get; } = [];

    /// <returns>How often a folder listing was enumerated</returns>
    public int ListingCount => _listingCount;

    /// <summary>
    /// When set, folder listings wait for it before enumerating.
    /// </summary>
    public ManualResetEventSlim? ListingGate { get; set; }

    public IDirectory Directory => Mock.Directory;

    public IDirectoryInfoFactory DirectoryInfo => _directoryInfoFactory ??= new CountingDirectoryInfoFactory(this);

    public IDriveInfoFactory DriveInfo => Mock.DriveInfo;

    public IFile File => Mock.File;

    public IFileInfoFactory FileInfo => Mock.FileInfo;

    public IFileStreamFactory FileStream => Mock.FileStream;

    public IFileSystemWatcherFactory FileSystemWatcher => _watcherFactory ??= new TestFileSystemWatcherFactory(this);

    public IFileVersionInfoFactory FileVersionInfo => Mock.FileVersionInfo;

    public IPath Path => Mock.Path;

    public IRandomAccess RandomAccess => Mock.RandomAccess;

    /// <returns>The single live watcher on <paramref name="nativePath"/></returns>
    public TestFileSystemWatcher GetLiveWatcher(string nativePath)
    {
        lock (Watchers)
            return Watchers.Single(watcher => watcher.Path == nativePath && !watcher.IsDisposed);
    }

    private void HandleListing()
    {
        Interlocked.Increment(ref _listingCount);
        ListingGate?.Wait(TimeSpan.FromSeconds(10));
    }

    private sealed class CountingDirectoryInfoFactory(TestFileSystem fileSystem) : IDirectoryInfoFactory
    {
        public IFileSystem FileSystem => fileSystem;

        public IDirectoryInfo New(string path) => new CountingDirectoryInfo(fileSystem, fileSystem.Mock.DirectoryInfo.New(path));

        public IDirectoryInfo? Wrap(DirectoryInfo? directoryInfo) => fileSystem.Mock.DirectoryInfo.Wrap(directoryInfo);
    }

    /// <summary>
    /// Counts and gates full listings, ie. enumerations with the <c>*</c> pattern.
    /// </summary>
    private sealed class CountingDirectoryInfo(TestFileSystem fileSystem, IDirectoryInfo inner) : IDirectoryInfo
    {
        public IEnumerable<IFileSystemInfo> EnumerateFileSystemInfos(string searchPattern, EnumerationOptions enumerationOptions)
        {
            if (searchPattern == "*")
                fileSystem.HandleListing();
            // MockFileSystem throws for any AttributesToSkip but the default, which would skip hidden files.
            // It skips nothing with a SearchOption, which matches the options the VFS passes.
            if (enumerationOptions.RecurseSubdirectories)
                throw new NotSupportedException("Only top level enumeration is supported.");
            return inner.EnumerateFileSystemInfos(searchPattern, SearchOption.TopDirectoryOnly);
        }

        public IFileSystem FileSystem => fileSystem;
        public IDirectoryInfo? Parent => inner.Parent;
        public IDirectoryInfo Root => inner.Root;
        public FileAttributes Attributes { get => inner.Attributes; set => inner.Attributes = value; }
        public DateTime CreationTime { get => inner.CreationTime; set => inner.CreationTime = value; }
        public DateTime CreationTimeUtc { get => inner.CreationTimeUtc; set => inner.CreationTimeUtc = value; }
        public bool Exists => inner.Exists;
        public string Extension => inner.Extension;
        public string FullName => inner.FullName;
        public DateTime LastAccessTime { get => inner.LastAccessTime; set => inner.LastAccessTime = value; }
        public DateTime LastAccessTimeUtc { get => inner.LastAccessTimeUtc; set => inner.LastAccessTimeUtc = value; }
        public DateTime LastWriteTime { get => inner.LastWriteTime; set => inner.LastWriteTime = value; }
        public DateTime LastWriteTimeUtc { get => inner.LastWriteTimeUtc; set => inner.LastWriteTimeUtc = value; }
        public string? LinkTarget => inner.LinkTarget;
        public string Name => inner.Name;
        public UnixFileMode UnixFileMode
        {
            get => inner.UnixFileMode;
            // Never called by the tests; only there to complete the interface
#pragma warning disable CA1416
            set => inner.UnixFileMode = value;
#pragma warning restore CA1416
        }
        public void Create() => inner.Create();
        public IDirectoryInfo CreateSubdirectory(string path) => inner.CreateSubdirectory(path);
        public void CreateAsSymbolicLink(string pathToTarget) => inner.CreateAsSymbolicLink(pathToTarget);
        public void Delete() => inner.Delete();
        public void Delete(bool recursive) => inner.Delete(recursive);
        public IEnumerable<IDirectoryInfo> EnumerateDirectories() => inner.EnumerateDirectories();
        public IEnumerable<IDirectoryInfo> EnumerateDirectories(string searchPattern) => inner.EnumerateDirectories(searchPattern);
        public IEnumerable<IDirectoryInfo> EnumerateDirectories(string searchPattern, SearchOption searchOption) => inner.EnumerateDirectories(searchPattern, searchOption);
        public IEnumerable<IDirectoryInfo> EnumerateDirectories(string searchPattern, EnumerationOptions enumerationOptions) => inner.EnumerateDirectories(searchPattern, enumerationOptions);
        public IEnumerable<IFileInfo> EnumerateFiles() => inner.EnumerateFiles();
        public IEnumerable<IFileInfo> EnumerateFiles(string searchPattern) => inner.EnumerateFiles(searchPattern);
        public IEnumerable<IFileInfo> EnumerateFiles(string searchPattern, SearchOption searchOption) => inner.EnumerateFiles(searchPattern, searchOption);
        public IEnumerable<IFileInfo> EnumerateFiles(string searchPattern, EnumerationOptions enumerationOptions) => inner.EnumerateFiles(searchPattern, enumerationOptions);
        public IEnumerable<IFileSystemInfo> EnumerateFileSystemInfos() => inner.EnumerateFileSystemInfos();
        public IEnumerable<IFileSystemInfo> EnumerateFileSystemInfos(string searchPattern) => inner.EnumerateFileSystemInfos(searchPattern);
        public IEnumerable<IFileSystemInfo> EnumerateFileSystemInfos(string searchPattern, SearchOption searchOption) => inner.EnumerateFileSystemInfos(searchPattern, searchOption);
        public IDirectoryInfo[] GetDirectories() => inner.GetDirectories();
        public IDirectoryInfo[] GetDirectories(string searchPattern) => inner.GetDirectories(searchPattern);
        public IDirectoryInfo[] GetDirectories(string searchPattern, SearchOption searchOption) => inner.GetDirectories(searchPattern, searchOption);
        public IDirectoryInfo[] GetDirectories(string searchPattern, EnumerationOptions enumerationOptions) => inner.GetDirectories(searchPattern, enumerationOptions);
        public IFileInfo[] GetFiles() => inner.GetFiles();
        public IFileInfo[] GetFiles(string searchPattern) => inner.GetFiles(searchPattern);
        public IFileInfo[] GetFiles(string searchPattern, SearchOption searchOption) => inner.GetFiles(searchPattern, searchOption);
        public IFileInfo[] GetFiles(string searchPattern, EnumerationOptions enumerationOptions) => inner.GetFiles(searchPattern, enumerationOptions);
        public IFileSystemInfo[] GetFileSystemInfos() => inner.GetFileSystemInfos();
        public IFileSystemInfo[] GetFileSystemInfos(string searchPattern) => inner.GetFileSystemInfos(searchPattern);
        public IFileSystemInfo[] GetFileSystemInfos(string searchPattern, SearchOption searchOption) => inner.GetFileSystemInfos(searchPattern, searchOption);
        public IFileSystemInfo[] GetFileSystemInfos(string searchPattern, EnumerationOptions enumerationOptions) => inner.GetFileSystemInfos(searchPattern, enumerationOptions);
        public void MoveTo(string destDirName) => inner.MoveTo(destDirName);
        public void Refresh() => inner.Refresh();
        public IFileSystemInfo? ResolveLinkTarget(bool returnFinalTarget) => inner.ResolveLinkTarget(returnFinalTarget);
    }

    private sealed class TestFileSystemWatcherFactory(TestFileSystem fileSystem) : IFileSystemWatcherFactory
    {
        public IFileSystem FileSystem => fileSystem;

        public IFileSystemWatcher New() => New("");

        public IFileSystemWatcher New(string path) => New(path, "*");

        public IFileSystemWatcher New(string path, string filter)
        {
            if (fileSystem.FailingWatchPaths.Contains(path))
                throw new ArgumentException($"The directory name '{path}' does not exist.", nameof(path));
            var watcher = new TestFileSystemWatcher(fileSystem, path, filter);
            lock (fileSystem.Watchers)
                fileSystem.Watchers.Add(watcher);
            return watcher;
        }

        public IFileSystemWatcher? Wrap(FileSystemWatcher? fileSystemWatcher) => throw new NotSupportedException();
    }

    private IDirectoryInfoFactory? _directoryInfoFactory;
    private IFileSystemWatcherFactory? _watcherFactory;
    private int _listingCount;
}

/// <summary>
/// A watcher that raises its events only when a test calls <see cref="Raise"/>, <see cref="RaiseRenamed"/> or <see cref="RaiseError"/>.
/// </summary>
internal sealed class TestFileSystemWatcher(IFileSystem fileSystem, string path, string filter) : IFileSystemWatcher
{
    public bool IsDisposed { get; private set; }

    public IFileSystem FileSystem => fileSystem;
    public IContainer? Container => null;
    public bool EnableRaisingEvents { get; set; }
    public string Filter { get; set; } = filter;
    public System.Collections.ObjectModel.Collection<string> Filters { get; } = [filter];
    public bool IncludeSubdirectories { get; set; }
    public int InternalBufferSize { get; set; } = 8192;
    public NotifyFilters NotifyFilter { get; set; }
    public string Path { get; set; } = path;
    public ISite? Site { get; set; }
    public ISynchronizeInvoke? SynchronizingObject { get; set; }

    public event FileSystemEventHandler? Changed;
    public event FileSystemEventHandler? Created;
    public event FileSystemEventHandler? Deleted;
    public event ErrorEventHandler? Error;
    public event RenamedEventHandler? Renamed;

    public void Raise(WatcherChangeTypes changeType, string name)
    {
        var e = new FileSystemEventArgs(changeType, Path, name);
        var handler = changeType switch
        {
            WatcherChangeTypes.Created => Created,
            WatcherChangeTypes.Deleted => Deleted,
            WatcherChangeTypes.Changed => Changed,
            _ => throw new ArgumentException($"Use {nameof(RaiseRenamed)} for {changeType}.", nameof(changeType)),
        };
        if (EnableRaisingEvents)
            handler?.Invoke(this, e);
    }

    public void RaiseRenamed(string oldName, string name)
    {
        if (EnableRaisingEvents)
            Renamed?.Invoke(this, new RenamedEventArgs(WatcherChangeTypes.Renamed, Path, name, oldName));
    }

    public void RaiseError()
    {
        if (EnableRaisingEvents)
            Error?.Invoke(this, new ErrorEventArgs(new InternalBufferOverflowException()));
    }

    public void BeginInit()
    {
    }

    public void EndInit()
    {
    }

    public IWaitForChangedResult WaitForChanged(WatcherChangeTypes changeType) => throw new NotSupportedException();

    public IWaitForChangedResult WaitForChanged(WatcherChangeTypes changeType, int timeout) => throw new NotSupportedException();

    public IWaitForChangedResult WaitForChanged(WatcherChangeTypes changeType, TimeSpan timeout) => throw new NotSupportedException();

    public void Dispose()
    {
        IsDisposed = true;
        EnableRaisingEvents = false;
    }
}
