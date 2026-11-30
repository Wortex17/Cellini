using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.Paths;
using Cellini.Core.VFS;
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
    public async Task ListAsync_RejectsFacetSteps()
    {
        using var vfs = CreateVirtualFileSystem(new TestFileSystem());

        await Assert.ThrowsAsync<ArgumentException>(() => vfs.ListAsync(NodePath.Parse(FolderPath("a.zip") + "/:archive")));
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

        var entries = await vfs.ListAsync(VFSPaths.RootPath);

        Assert.Contains(entries, entry => entry is { Name: "C:", Kind: VFSEntryKind.Drive });
        Assert.Contains(entries, entry => entry is { Name: "D:", Kind: VFSEntryKind.Drive });
    }

    [Fact]
    public async Task ListAsync_SharesConcurrentReads()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/b.txt"), new MockFileData(""));
        using var gate = new ManualResetEventSlim();
        fileSystem.ListingGate = gate;
        using var vfs = CreateVirtualFileSystem(fileSystem);

        var first = vfs.ListAsync(FolderPath("a"));
        var second = vfs.ListAsync(FolderPath("a"));
        await WaitUntil(() => fileSystem.ListingCount == 1);
        gate.Set();

        Assert.Same(await first, await second);
        Assert.Equal(1, fileSystem.ListingCount);
    }

    [Fact]
    public async Task ListAsync_CancellingOneCallerKeepsTheSharedRead()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/b.txt"), new MockFileData(""));
        using var gate = new ManualResetEventSlim();
        fileSystem.ListingGate = gate;
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var cancellation = new CancellationTokenSource();

        var cancelled = vfs.ListAsync(FolderPath("a"), cancellation.Token);
        var kept = vfs.ListAsync(FolderPath("a"));
        await WaitUntil(() => fileSystem.ListingCount == 1);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        gate.Set();

        Assert.Single(await kept);
        Assert.Equal(1, fileSystem.ListingCount);
    }

    [Fact(Skip = "Flaky when the whole suite runs in parallel, also without the new graph code. Covers the old model, which refactoring step 5 removes. See design/Refactoring.md.")]
    public async Task ListAsync_ReadsAnewWhenUnwatched()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        using var vfs = CreateVirtualFileSystem(fileSystem);

        await vfs.ListAsync(FolderPath("a"));
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/new.txt"), new MockFileData(""));
        var entries = await vfs.ListAsync(FolderPath("a"));

        Assert.Single(entries);
        Assert.Equal(2, fileSystem.ListingCount);
    }

    [Fact]
    public async Task ListAsync_CachesWhileWatchedUntilChanged()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var subscription = vfs.Watch(FolderPath("a"), _ => { });

        var first = await vfs.ListAsync(FolderPath("a"));
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/new.txt"), new MockFileData(""));
        var cached = await vfs.ListAsync(FolderPath("a"));
        fileSystem.GetLiveWatcher(TestFileSystem.NativePath("a")).Raise(WatcherChangeTypes.Created, "new.txt");
        var changed = await vfs.ListAsync(FolderPath("a"));

        Assert.Same(first, cached);
        Assert.Equal("new.txt", Assert.Single(changed).Name);
        Assert.Equal(2, fileSystem.ListingCount);
    }

    [Fact]
    public async Task GetEntryAsync_FindsEntryInItsActualCasing()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/Readme.TXT"), new MockFileData(""));
        using var vfs = CreateVirtualFileSystem(fileSystem);

        var exact = await vfs.GetEntryAsync(FolderPath("a"), "Readme.TXT");
        var otherCasing = await vfs.GetEntryAsync(FolderPath("a"), "readme.txt");

        Assert.Equal("Readme.TXT", exact?.Name);
        // Only Windows file systems are case-insensitive
        Assert.Equal(OperatingSystem.IsWindows() ? "Readme.TXT" : null, otherCasing?.Name);
        Assert.Equal(0, fileSystem.ListingCount);
    }

    [Theory]
    [InlineData("missing.txt")]
    [InlineData("..")]
    [InlineData("sub/b.txt")]
    public async Task GetEntryAsync_ReturnsNullForNamesNotInTheFolder(string name)
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/sub/b.txt"), new MockFileData(""));
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a.txt"), new MockFileData(""));
        using var vfs = CreateVirtualFileSystem(fileSystem);

        Assert.Null(await vfs.GetEntryAsync(FolderPath("a"), name));
    }

    [Fact]
    public void Watch_SharesOneWatcherPerFolder()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        using var vfs = CreateVirtualFileSystem(fileSystem);

        var first = vfs.Watch(FolderPath("a"), _ => { });
        var second = vfs.Watch(FolderPath("a"), _ => { });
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

        using var subscription = vfs.Watch(FolderPath("a"), change =>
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

        var subscription = vfs.Watch(FolderPath("a"), _ => Interlocked.Increment(ref changeCount));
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

        using var subscription = vfs.Watch(VFSPaths.RootPath, change =>
        {
            lock (changes)
                changes.Add(change);
        });
        time.Advance(TimeSpan.FromSeconds(1));
        var changesBeforeArrival = changes.Count;
        fileSystem.Mock.AddDrive("E:", new MockDriveData());
        time.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(0, changesBeforeArrival);
        Assert.Equal(new VFSChange(VFSPaths.RootPath, VFSChangeKind.Created, "E:"), Assert.Single(changes));
    }

    [Fact]
    public async Task Watch_ReportsChangesOnTheRealFileSystem()
    {
        var nativeFolderPath = Directory.CreateTempSubdirectory("cellini-vfs-").FullName;
        try
        {
            Assert.True(VFSPaths.TryFromNativePath(nativeFolderPath, out var folderPath));
            using var vfs = new VirtualFileSystem(new FileSystem(), NullLogger<VirtualFileSystem>.Instance);
            var changes = new List<VFSChange>();
            using var subscription = vfs.Watch(folderPath, change =>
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

    internal static NodePath FolderPath(string relativePath)
    {
        Assert.True(VFSPaths.TryFromNativePath(TestFileSystem.NativePath(relativePath), out var path));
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

    private static VirtualFileSystem CreateVirtualFileSystem(TestFileSystem fileSystem) => new(fileSystem, NullLogger<VirtualFileSystem>.Instance);
}
