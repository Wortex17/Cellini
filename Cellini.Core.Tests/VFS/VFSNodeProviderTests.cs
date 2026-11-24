using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.Nodes;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;
using static Cellini.Core.Tests.VFS.VirtualFileSystemTests;

namespace Cellini.Core.Tests.VFS;

public class VFSNodeProviderTests
{
    [Fact]
    public async Task ResolveAsync_DescribesFilesWithoutListing()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/b.txt"), new MockFileData("12345"));
        using var vfs = new VirtualFileSystem(fileSystem, NullLogger<VirtualFileSystem>.Instance);
        var store = new NodeStore(new VFSNodeProvider(vfs, NullLogger<VFSNodeProvider>.Instance), NullLogger<NodeStore>.Instance);

        var result = await store.ResolveAsync(FolderPath("a/b.txt"));

        Assert.True(result.IsSuccess);
        Assert.Equal(5, result.Node.Attributes.Size);
        Assert.Equal("TXT File", result.Node.Attributes.TypeDescription);
        Assert.Equal(0, fileSystem.ListingCount);
    }

    [Fact]
    public async Task VisitedFolder_PicksUpWatchedChanges()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/keep.txt"), new MockFileData(""));
        using var vfs = new VirtualFileSystem(fileSystem, NullLogger<VirtualFileSystem>.Instance);
        var store = new NodeStore(new VFSNodeProvider(vfs, NullLogger<VFSNodeProvider>.Instance), NullLogger<NodeStore>.Instance, TimeSpan.FromMilliseconds(1));
        var node = (await store.ResolveAsync(FolderPath("a"))).Node!;

        using (store.AcquireViewState(this, node, NodeViewState.Visited))
        {
            await WaitUntil(() => node.ChildrenState == NodeChildrenState.Discovered);
            fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/new.txt"), new MockFileData(""));
            fileSystem.GetLiveWatcher(TestFileSystem.NativePath("a")).Raise(WatcherChangeTypes.Created, "new.txt");
            await WaitUntil(() => node.Children.Count == 2);
        }

        Assert.True(Assert.Single(fileSystem.Watchers).IsDisposed);
    }

    [Fact]
    public async Task Drives_AreDescribedByTypeAndLabel()
    {
        // Drives only exist on Windows
        if (!OperatingSystem.IsWindows())
            return;
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDrive("D:", new MockDriveData { DriveType = DriveType.Removable, VolumeLabel = "Stick", IsReady = true });
        using var vfs = new VirtualFileSystem(fileSystem, NullLogger<VirtualFileSystem>.Instance);
        var store = new NodeStore(new VFSNodeProvider(vfs, NullLogger<VFSNodeProvider>.Instance), NullLogger<NodeStore>.Instance);

        var result = await store.ResolveAsync(VFSPaths.RootPath.Append("D:"));

        Assert.True(result.IsSuccess);
        Assert.Equal("Stick (D:)", result.Node.Attributes.DisplayName);
        Assert.Equal("Removable Disk", result.Node.Attributes.TypeDescription);
    }
}
