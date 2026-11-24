using Cellini.Core.Paths;
using Cellini.Core.VFS;

namespace Cellini.Core.Tests.VFS;

public class VFSPathsTests
{
    [Fact]
    public void NativePath_RoundTrips()
    {
        var nativePath = OperatingSystem.IsWindows() ? @"C:\Users\me\a b.txt" : "/home/me/a b.txt";

        Assert.True(VFSPaths.TryFromNativePath(nativePath, out var path));
        Assert.Equal(nativePath, VFSPaths.ToNativePath(path));
    }

    [Fact]
    public void FromNativePath_UsesFileUriLayout()
    {
        var nativePath = OperatingSystem.IsWindows() ? @"c:\dir" : "/dir";
        var expected = OperatingSystem.IsWindows() ? "vfs:///C:/dir" : "vfs:///dir";

        Assert.True(VFSPaths.TryFromNativePath(nativePath, out var path));
        Assert.Equal(expected, path.ToString());
    }

    [Fact]
    public void ToNativePath_OfDrive_IsDriveRoot()
    {
        // Drive letters only exist on Windows
        if (!OperatingSystem.IsWindows())
            return;

        Assert.Equal(@"C:\", VFSPaths.ToNativePath(NodePath.Parse("vfs:///C:")));
    }

    [Theory]
    [InlineData("relative/path")]
    [InlineData("")]
    public void TryFromNativePath_RejectsRelativePaths(string nativePath)
    {
        Assert.False(VFSPaths.TryFromNativePath(nativePath, out _));
    }

    [Fact]
    public void ToNativePath_RejectsFacetSteps()
    {
        Assert.Null(VFSPaths.ToNativePath(NodePath.Parse("vfs:///C:/a.zip/:archive")));
    }
}
