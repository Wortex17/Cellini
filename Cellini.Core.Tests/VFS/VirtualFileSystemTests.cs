using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.VFS;
using Cellini.Core.VFS.Watching;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Cellini.Core.Tests.VFS;

public class VirtualFileSystemTests
{
    [Fact]
    public async Task ListAsync_ListsFilesAndDirectories()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/b.txt"), new MockFileData("123"));
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a/sub"));
        using var vfs = CreateVirtualFileSystem(fileSystem);

        var entries = await vfs.ListAsync(FolderPath("a"));

        var file = Assert.Single(entries, entry => entry.Name == "b.txt");
        Assert.Equal(VFSEntryKind.File, file.Kind);
        Assert.Equal(3, file.Size);
        var directory = Assert.Single(entries, entry => entry.Name == "sub");
        Assert.Equal(VFSEntryKind.Directory, directory.Kind);
        Assert.Null(directory.Size);
    }

    [Fact]
    public async Task ListAsync_ThrowsForMissingFolder()
    {
        using var vfs = CreateVirtualFileSystem(new TestFileSystem());

        await Assert.ThrowsAnyAsync<IOException>(() => vfs.ListAsync(FolderPath("missing")));
    }

    [Fact]
    public async Task ListAsync_ListsDrivesAtWindowsRoot()
    {
        // Drives only exist on Windows
        if (!OperatingSystem.IsWindows())
            return;
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(@"C:\a");
        fileSystem.Mock.AddDrive("D:", new MockDriveData());
        using var vfs = CreateVirtualFileSystem(fileSystem);

        var entries = await vfs.ListAsync(VFSPath.Root);

        Assert.Contains(entries, entry => entry is { Name: "C:", Kind: VFSEntryKind.Drive });
        Assert.Contains(entries, entry => entry is { Name: "D:", Kind: VFSEntryKind.Drive });
    }

    [Fact]
    public async Task GetEntryAsync_FindsEntryInItsActualCasing()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/Readme.TXT"), new MockFileData(""));
        using var vfs = CreateVirtualFileSystem(fileSystem);

        var exact = await vfs.GetEntryAsync(FolderPath("a").Combine("Readme.TXT"));
        var otherCasing = await vfs.GetEntryAsync(FolderPath("a").Combine("readme.txt"));

        Assert.Equal("Readme.TXT", exact?.Name);
        // Only Windows file systems are case-insensitive
        Assert.Equal(OperatingSystem.IsWindows() ? "Readme.TXT" : null, otherCasing?.Name);
        Assert.Equal(0, fileSystem.ListingCount);
    }

    // Names like ".." or "sub/b.txt" cannot reach the VFS, as VFSPath rejects them
    [Theory]
    [InlineData("missing.txt")]
    [InlineData("b.txt")]
    public async Task GetEntryAsync_ReturnsNullForNamesNotInTheFolder(string name)
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/sub/b.txt"), new MockFileData(""));
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a.txt"), new MockFileData(""));
        using var vfs = CreateVirtualFileSystem(fileSystem);

        Assert.Null(await vfs.GetEntryAsync(FolderPath("a").Combine(name)));
    }

    [Fact]
    public void Watch_SharesOneWatcherPerFolder()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        using var vfs = CreateVirtualFileSystem(fileSystem);

        var first = vfs.Subscribe(VFSWatchRequest.ForFolder(FolderPath("a"), WatchReason), _ => { });
        var second = vfs.Subscribe(VFSWatchRequest.ForFolder(FolderPath("a"), WatchReason), _ => { });
        var watcher = Assert.Single(fileSystem.Watchers);
        first.Dispose();
        var isDisposedWithOneLeft = watcher.IsDisposed;
        second.Dispose();

        Assert.False(isDisposedWithOneLeft);
        Assert.True(watcher.IsDisposed);
    }

    [Fact]
    public void Watch_ReportsWhatChanged()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        using var vfs = CreateVirtualFileSystem(fileSystem);
        var changes = new List<VFSChange>();

        using var subscription = vfs.Subscribe(VFSWatchRequest.ForFolder(FolderPath("a"), WatchReason), change =>
        {
            lock (changes)
                changes.Add(change);
        });
        var watcher = fileSystem.GetLiveWatcher(TestFileSystem.NativePath("a"));
        watcher.Raise(WatcherChangeTypes.Created, "x.txt");
        watcher.RaiseRenamed("x.txt", "y.txt");
        watcher.Raise(WatcherChangeTypes.Deleted, "y.txt");
        watcher.RaiseError();

        Assert.Equal(
        [
            new VFSChange(FolderPath("a"), VFSChangeKind.Created, "x.txt"),
            new VFSChange(FolderPath("a"), VFSChangeKind.Renamed, "y.txt", "x.txt"),
            new VFSChange(FolderPath("a"), VFSChangeKind.Deleted, "y.txt"),
            new VFSChange(FolderPath("a"), VFSChangeKind.Unknown, null),
        ], changes);
    }

    [Fact]
    public void Watch_StopsReportingOnceDisposed()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        using var vfs = CreateVirtualFileSystem(fileSystem);
        var changeCount = 0;

        var subscription = vfs.Subscribe(VFSWatchRequest.ForFolder(FolderPath("a"), WatchReason), _ => Interlocked.Increment(ref changeCount));
        var watcher = fileSystem.GetLiveWatcher(TestFileSystem.NativePath("a"));
        subscription.Dispose();
        // Events of a disposed watcher may still be on their way
        watcher.EnableRaisingEvents = true;
        watcher.Raise(WatcherChangeTypes.Created, "x.txt");

        Assert.Equal(0, changeCount);
    }

    [Fact]
    public void Watch_ReportsDrivesArrivingAtWindowsRoot()
    {
        // Drives only exist on Windows
        if (!OperatingSystem.IsWindows())
            return;
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(@"C:\a");
        var time = new FakeTimeProvider();
        using var vfs = new VirtualFileSystem(fileSystem, NullLogger<VirtualFileSystem>.Instance, TimeSpan.FromSeconds(1), time);
        var changes = new List<VFSChange>();

        using var subscription = vfs.Subscribe(VFSWatchRequest.ForFolder(VFSPath.Root, WatchReason), change =>
        {
            lock (changes)
                changes.Add(change);
        });
        time.Advance(TimeSpan.FromSeconds(1));
        var changesBeforeArrival = changes.Count;
        fileSystem.Mock.AddDrive("E:", new MockDriveData());
        time.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(0, changesBeforeArrival);
        Assert.Equal(new VFSChange(VFSPath.Root, VFSChangeKind.Created, "E:"), Assert.Single(changes));
    }

    [Fact]
    public async Task Watch_ReportsChangesOnTheRealFileSystem()
    {
        var nativeFolderPath = Directory.CreateTempSubdirectory("cellini-vfs-").FullName;
        try
        {
            Assert.True(VFSPath.TryFromNativePath(nativeFolderPath, out var folderPath));
            using var vfs = new VirtualFileSystem(new FileSystem(), NullLogger<VirtualFileSystem>.Instance);
            var changes = new List<VFSChange>();
            using var subscription = vfs.Subscribe(VFSWatchRequest.ForFolder(folderPath, WatchReason), change =>
            {
                lock (changes)
                    changes.Add(change);
            });
            var listingBefore = await vfs.ListAsync(folderPath);

            await File.WriteAllTextAsync(Path.Join(nativeFolderPath, "new.txt"), "");
            await WaitUntil(() =>
            {
                lock (changes)
                    return changes.Any(change => change is { Kind: VFSChangeKind.Created, Name: "new.txt" });
            });

            Assert.Empty(listingBefore);
            Assert.Equal("new.txt", Assert.Single(await vfs.ListAsync(folderPath)).Name);
        }
        finally
        {
            Directory.Delete(nativeFolderPath, recursive: true);
        }
    }

    internal static VFSPath FolderPath(string relativePath)
    {
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath(relativePath), out var path));
        return path;
    }

    internal static async Task WaitUntil(Func<bool> condition)
    {
        var timeout = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > timeout)
                throw new TimeoutException("Condition was not met in time.");
            await Task.Delay(5);
        }
    }

    private static readonly VFSReason WatchReason = new("test", "");

    private static VirtualFileSystem CreateVirtualFileSystem(TestFileSystem fileSystem) => new(fileSystem, NullLogger<VirtualFileSystem>.Instance);
}
