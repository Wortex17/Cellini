using Cellini.Core.NodeGraphR2;
using Cellini.Core.NodeGraphR2.FileSystem;
using Cellini.Core.Tests.VFS;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.NodeGraphR2.FileSystem;

// On Windows the casing is looked up case-insensitively, on Linux only exact names exist, so paths stay as they are
public sealed class VFSNodePathCasingResolverTests : IDisposable
{
    public VFSNodePathCasingResolverTests()
    {
        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("Music/Album"));
        _fileSystem.Mock.AddFile(TestFileSystem.NativePath("Music/Album/Songs.zip"), new("1"));
        _vfs = new VirtualFileSystem(_fileSystem, NullLogger<VirtualFileSystem>.Instance);
        _resolver = new VFSNodePathCasingResolver(_vfs, NullLogger<VFSNodePathCasingResolver>.Instance);
    }

    [Fact]
    public async Task ResolvesEverySegment()
    {
        var resolved = await _resolver.ResolveCasingAsync(PathOf("music/ALBUM/songs.zip"));

        Assert.Equal(OperatingSystem.IsWindows() ? PathOf("Music/Album/Songs.zip") : PathOf("music/ALBUM/songs.zip"), resolved);
    }

    [Fact]
    public async Task KeepsActualCasing()
    {
        Assert.Equal(PathOf("Music/Album"), await _resolver.ResolveCasingAsync(PathOf("Music/Album")));
    }

    [Fact]
    public async Task KeepsStepsFromFirstMissingOne()
    {
        var resolved = await _resolver.ResolveCasingAsync(PathOf("music/Missing/ALBUM"));

        Assert.Equal(OperatingSystem.IsWindows() ? PathOf("Music/Missing/ALBUM") : PathOf("music/Missing/ALBUM"), resolved);
    }

    [Fact]
    public async Task StopsBelowFacet()
    {
        var path = PathOf("Music/Album").Append("songs.zip", "archive").Append("Sub");

        var resolved = await _resolver.ResolveCasingAsync(path);

        var expectedName = OperatingSystem.IsWindows() ? "Songs.zip" : "songs.zip";
        Assert.Equal(PathOf("Music/Album").Append(expectedName, "archive").Append("Sub"), resolved);
    }

    public void Dispose() => _vfs.Dispose();

    private static NodePath PathOf(string relativePath)
    {
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath(relativePath), out var vfsPath));
        return VFSNodePaths.ToNodePath(vfsPath);
    }

    private readonly TestFileSystem _fileSystem = new();
    private readonly VirtualFileSystem _vfs;
    private readonly VFSNodePathCasingResolver _resolver;
}
