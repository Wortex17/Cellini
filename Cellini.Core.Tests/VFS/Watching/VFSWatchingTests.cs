using Cellini.Core.VFS;
using Cellini.Core.VFS.Watching;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.VFS.Watching;

// Subscriptions on the VFS over a mock file system, with watchers fired by hand. Test watchers raise their events synchronously.
public sealed class VFSWatchingTests : IDisposable
{
    public VFSWatchingTests()
    {
        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("b"));
        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("c"));
    }

    [Fact]
    public void FolderSubscription_IsToldAboutItsEntries()
    {
        using var vfs = CreateVFS();
        var changes = new List<VFSChange>();

        using var subscription = vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("a"), Reason), changes.Add);
        Watcher("a").Raise(WatcherChangeTypes.Created, "x.txt");

        Assert.Equal(VFSWatchState.Awake, subscription.State);
        var change = Assert.Single(changes);
        Assert.Equal((VFSChangeKind.Created, "x.txt", PathOf("a")), (change.Kind, change.Name, change.FolderPath));
    }

    [Fact]
    public void FileSubscriptionAndFilter_AreOnlyToldAboutWhatTheyMatch()
    {
        using var vfs = CreateVFS();
        var fileChanges = new List<VFSChange>();
        var mp3Changes = new List<VFSChange>();
        using var file = vfs.Subscribe(VFSWatchRequest.ForFile(PathOf("a/01.mp3"), Reason), fileChanges.Add);
        using var mp3s = vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("a"), Reason) with { Filter = "*.mp3" }, mp3Changes.Add);

        Watcher("a").Raise(WatcherChangeTypes.Changed, "01.mp3");
        Watcher("a").Raise(WatcherChangeTypes.Changed, "02.mp3");
        Watcher("a").Raise(WatcherChangeTypes.Changed, "cover.jpg");

        Assert.Equal(["01.mp3"], fileChanges.Select(change => change.Name));
        Assert.Equal(["01.mp3", "02.mp3"], mp3Changes.Select(change => change.Name));
    }

    [Fact]
    public void UnknownChange_ReachesEverySubscriptionOfTheFolder()
    {
        using var vfs = CreateVFS();
        var changes = new List<VFSChange>();
        using var file = vfs.Subscribe(VFSWatchRequest.ForFile(PathOf("a/01.mp3"), Reason), changes.Add);
        using var filtered = vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("a"), Reason) with { Filter = "*.flac" }, changes.Add);

        Watcher("a").RaiseError();

        Assert.Equal([VFSChangeKind.Unknown, VFSChangeKind.Unknown], changes.Select(change => change.Kind));
    }

    [Fact]
    public void SubscriptionsOnOneFolder_ShareOneWatcher_AndTheLastStopsIt()
    {
        using var vfs = CreateVFS();
        var folder = vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("a"), new VFSReason("browser", "a")), _ => { });
        var file = vfs.Subscribe(VFSWatchRequest.ForFile(PathOf("a/01.mp3"), new VFSReason("music", "01")) with { Priority = VFSWatchPriority.High }, _ => { });

        var watcherInfo = Assert.Single(vfs.GetWatchers());
        Assert.Equal((PathOf("a"), VFSWatchState.Awake, VFSWatchPriority.High), (watcherInfo.FolderPath, watcherInfo.State, watcherInfo.Priority));
        Assert.Equal(["browser", "music"], watcherInfo.Subscriptions.Select(subscription => subscription.Reason.Category));
        var watcher = Watcher("a");
        Assert.Single(_fileSystem.Watchers);

        folder.Dispose();
        Assert.False(watcher.IsDisposed);
        file.Dispose();
        Assert.True(watcher.IsDisposed);
        Assert.Empty(vfs.GetWatchers());
    }

    [Fact]
    public void FollowingSubscription_FollowsARenameWithinTheFolder()
    {
        using var vfs = CreateVFS();
        var followed = new List<VFSChange>();
        var unfollowed = new List<VFSChange>();
        using var following = vfs.Subscribe(VFSWatchRequest.ForFile(PathOf("a/01.mp3"), Reason) with { IsFollowing = true }, followed.Add);
        using var staying = vfs.Subscribe(VFSWatchRequest.ForFile(PathOf("a/01.mp3"), Reason), unfollowed.Add);

        Watcher("a").RaiseRenamed("01.mp3", "01 - Intro.mp3");
        Watcher("a").Raise(WatcherChangeTypes.Changed, "01 - Intro.mp3");

        Assert.Equal(PathOf("a/01 - Intro.mp3"), following.Path);
        Assert.Equal([VFSChangeKind.Renamed, VFSChangeKind.Changed], followed.Select(change => change.Kind));
        Assert.Equal(PathOf("a/01.mp3"), staying.Path);
        Assert.Equal([VFSChangeKind.Renamed], unfollowed.Select(change => change.Kind));
    }

    [Fact]
    public void AtCapacity_LowerPriorityGoesDormant_AndWakesUpWhenRoomFrees()
    {
        using var vfs = CreateVFS(maxWatcherCount: 1);
        var states = new List<VFSWatchState>();
        using var low = vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("a"), Reason) with { Priority = VFSWatchPriority.Low }, _ => { });
        low.StateChanged += (_, e) => states.Add(e.State);
        var lowWatcher = Watcher("a");

        var high = vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("b"), Reason) with { Priority = VFSWatchPriority.High }, _ => { });

        Assert.Equal(VFSWatchState.Dormant, low.State);
        Assert.Equal(VFSWatchState.Awake, high.State);
        Assert.True(lowWatcher.IsDisposed);
        Assert.Equal(VFSWatchState.Dormant, vfs.GetWatchers().Single(watcher => watcher.FolderPath == PathOf("a")).State);

        high.Dispose();

        Assert.Equal(VFSWatchState.Awake, low.State);
        Assert.Equal([VFSWatchState.Dormant, VFSWatchState.Awake], states);
        Assert.False(Watcher("a").IsDisposed);
    }

    [Fact]
    public void AtCapacity_AmongEqualPriorities_TheYoungestGoesDormant()
    {
        using var vfs = CreateVFS(maxWatcherCount: 1);

        using var older = vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("a"), Reason), _ => { });
        using var younger = vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("b"), Reason), _ => { });

        Assert.Equal(VFSWatchState.Awake, older.State);
        Assert.Equal(VFSWatchState.Dormant, younger.State);
    }

    [Fact]
    public void FailingWatcher_IsUnavailable_AndLeavesItsPlaceToOthers()
    {
        _fileSystem.FailingWatchPaths.Add(TestFileSystem.NativePath("a"));
        using var vfs = CreateVFS(maxWatcherCount: 1);

        using var failing = vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("a"), Reason) with { Priority = VFSWatchPriority.High }, _ => { });
        using var other = vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("b"), Reason), _ => { });

        Assert.Equal(VFSWatchState.Unavailable, failing.State);
        Assert.Equal(VFSWatchState.Awake, other.State);
    }

    [Fact]
    public void NetworkShare_IsUnavailable_WithoutException()
    {
        using var vfs = CreateVFS();

        using var subscription = vfs.Subscribe(VFSWatchRequest.ForFolder(VFSPath.Parse("vfs://server/share/dir"), Reason), _ => { });

        Assert.Equal(VFSWatchState.Unavailable, subscription.State);
    }

    [Fact]
    public void InvalidRequests_AreRejected()
    {
        using var vfs = CreateVFS();

        Assert.Throws<ArgumentException>(() => vfs.Subscribe(VFSWatchRequest.ForFile(VFSPath.Root, Reason), _ => { }));
        Assert.Throws<ArgumentException>(() => vfs.Subscribe(VFSWatchRequest.ForFile(PathOf("a/x.txt"), Reason) with { Filter = "*.txt" }, _ => { }));
        Assert.Throws<ArgumentException>(() => vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("a"), Reason) with { IsFollowing = true }, _ => { }));
    }

    [Fact]
    public void Bundle_ReportsAllItsSubscriptionsToOneHandler_AndDisposesThemAsOne()
    {
        using var vfs = CreateVFS();
        var changes = new List<VFSChange>();
        var bundle = new VFSWatchBundle(vfs, changes.Add);
        bundle.Subscribe(VFSWatchRequest.ForFile(PathOf("a/01.mp3"), Reason));
        bundle.Subscribe(VFSWatchRequest.ForFile(PathOf("b/02.mp3"), Reason));

        Watcher("a").Raise(WatcherChangeTypes.Changed, "01.mp3");
        Watcher("b").Raise(WatcherChangeTypes.Changed, "02.mp3");
        bundle.Dispose();

        Assert.Equal(["01.mp3", "02.mp3"], changes.Select(change => change.Name));
        Assert.All(bundle.Subscriptions, subscription => Assert.True(subscription.IsDisposed));
        Assert.Empty(vfs.GetWatchers());
        Assert.Throws<ObjectDisposedException>(() => bundle.Subscribe(VFSWatchRequest.ForFile(PathOf("c/03.mp3"), Reason)));
    }

    [Fact]
    public void DisposedVFS_StopsWatching_AndSubscriptionsStayDisposable()
    {
        var vfs = CreateVFS();
        var subscription = vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("a"), Reason), _ => { });
        var watcher = Watcher("a");

        vfs.Dispose();
        subscription.Dispose();

        Assert.True(watcher.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => vfs.Subscribe(VFSWatchRequest.ForFolder(PathOf("b"), Reason), _ => { }));
    }

    public void Dispose()
    {
    }

    private VirtualFileSystem CreateVFS(int maxWatcherCount = 16)
    {
        return new VirtualFileSystem(_fileSystem, NullLogger<VirtualFileSystem>.Instance, watchOptions: new VFSWatchOptions(maxWatcherCount));
    }

    private TestFileSystemWatcher Watcher(string relativePath) => _fileSystem.GetLiveWatcher(TestFileSystem.NativePath(relativePath));

    private static VFSPath PathOf(string relativePath)
    {
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath(relativePath), out var path));
        return path;
    }

    private static readonly VFSReason Reason = new("test", "");

    private readonly TestFileSystem _fileSystem = new();
}
