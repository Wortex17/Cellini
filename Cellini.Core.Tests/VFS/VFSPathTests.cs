using Cellini.Core.VFS;

namespace Cellini.Core.Tests.VFS;

// Samples from design/VFS.md, "Unified paths"
public class VFSPathTests
{
    [Theory]
    [InlineData("vfs:///")]
    [InlineData("vfs:///C:")]
    [InlineData("vfs:///C:/Music/My Album/01 - Intro.mp3")]
    [InlineData("vfs:///C:/dir/50%25 off.txt")]
    [InlineData("vfs:///home/me/what%3F.txt")]
    [InlineData("vfs:///home/me/%23notes")]
    [InlineData("vfs:///home/me/.config")]
    [InlineData(@"vfs:///home/me/a\b.txt")]
    [InlineData("vfs://server/share/dir")]
    public void Parse_RoundTrips(string text)
    {
        Assert.Equal(text, VFSPath.Parse(text, VFSPathFlavor.Windows).ToString());
    }

    [Theory]
    [InlineData("vfs:///c:/dir", "vfs:///C:/dir")]
    [InlineData("vfs:///C:/dir/sub/../a.txt", "vfs:///C:/dir/a.txt")]
    [InlineData("vfs:///C:/dir/./a.txt", "vfs:///C:/dir/a.txt")]
    [InlineData("vfs:///C:/dir/", "vfs:///C:/dir")]
    [InlineData("vfs:///..", "vfs:///")]
    [InlineData("VFS:///C:", "vfs:///C:")]
    public void Parse_Normalizes(string text, string expected)
    {
        Assert.Equal(expected, VFSPath.Parse(text, VFSPathFlavor.Windows).ToString());
    }

    [Fact]
    public void Parse_KeepsDriveLetterCaseOnUnix()
    {
        Assert.Equal("vfs:///c:/dir", VFSPath.Parse("vfs:///c:/dir", VFSPathFlavor.Unix).ToString());
    }

    [Fact]
    public void Parse_DecodesNames()
    {
        var path = VFSPath.Parse("vfs:///C:/dir/50%25 off.txt");

        Assert.Equal(["C:", "dir", "50% off.txt"], path.Segments.ToArray());
    }

    [Fact]
    public void Parse_ReadsAuthorityAsNetworkShareHost()
    {
        var path = VFSPath.Parse("vfs://server/share/dir");

        Assert.Equal("server", path.Authority);
        Assert.Equal(["share", "dir"], path.Segments.ToArray());
    }

    [Theory]
    [InlineData("file:///C:/dir")]
    [InlineData("vfs:")]
    [InlineData("vfs:///C:/dir?x")]
    [InlineData("vfs:///C:/dir#x")]
    [InlineData("vfs:///C://dir")]
    [InlineData("vfs:///C:/a%2Fb")]
    [InlineData("vfs:///C:/a%2")]
    public void TryParse_RejectsInvalidText(string text)
    {
        Assert.False(VFSPath.TryParse(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Equals_ComparesOrdinally()
    {
        Assert.NotEqual(VFSPath.Parse("vfs:///C:/Dir"), VFSPath.Parse("vfs:///C:/dir"));
        Assert.Equal(VFSPath.Parse("vfs:///C:/dir"), VFSPath.Parse("vfs:///C:/dir/"));
    }

    [Fact]
    public void ParentNameAndCombine_NavigateTheTree()
    {
        var path = VFSPath.Parse("vfs:///C:/dir/a.txt");

        Assert.Equal("a.txt", path.Name);
        Assert.Equal(VFSPath.Parse("vfs:///C:/dir"), path.Parent);
        Assert.Equal(path, path.Parent!.Combine("a.txt"));
        Assert.True(VFSPath.Root.IsRoot);
        Assert.Null(VFSPath.Root.Parent);
        Assert.Null(VFSPath.Root.Name);
        Assert.True(VFSPath.Parse("vfs:///C:").IsAncestorOrSelfOf(path));
        Assert.False(path.IsAncestorOrSelfOf(path.Parent));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/b")]
    public void Combine_RejectsInvalidNames(string name)
    {
        Assert.Throws<ArgumentException>(() => VFSPath.Root.Combine(name));
    }

    // Samples from design/VFS.md, "Native paths"
    [Theory]
    [InlineData(@"C:\dir\a.txt", "vfs:///C:/dir/a.txt", @"C:\dir\a.txt")]
    [InlineData("C:/dir/a.txt", "vfs:///C:/dir/a.txt", @"C:\dir\a.txt")]
    [InlineData(@"c:\dir\", "vfs:///C:/dir", @"C:\dir")]
    [InlineData(@"C:\", "vfs:///C:", @"C:\")]
    [InlineData(@"\\server\share\dir", "vfs://server/share/dir", @"\\server\share\dir")]
    [InlineData(@"C:\dir\50% off.txt", "vfs:///C:/dir/50%25 off.txt", @"C:\dir\50% off.txt")]
    [InlineData(@"C:\dir\sub\..\a.txt", "vfs:///C:/dir/a.txt", @"C:\dir\a.txt")]
    [InlineData(@"C:\..\a.txt", "vfs:///C:/a.txt", @"C:\a.txt")]
    [InlineData(@"\\server\share\..\dir", "vfs://server/share/dir", @"\\server\share\dir")]
    [InlineData("\"C:\\My dir\\a.txt\"", "vfs:///C:/My dir/a.txt", @"C:\My dir\a.txt")]
    [InlineData("  'C:\\dir'  ", "vfs:///C:/dir", @"C:\dir")]
    [InlineData("file:///C:/dir/a%20b.txt", "vfs:///C:/dir/a b.txt", @"C:\dir\a b.txt")]
    [InlineData("file://server/share/dir", "vfs://server/share/dir", @"\\server\share\dir")]
    public void NativePath_Windows_ConvertsBothWays(string native, string expected, string backToNative)
    {
        Assert.True(VFSPath.TryFromNativePath(native, out var path, VFSPathFlavor.Windows));
        Assert.Equal(expected, path.ToString());
        Assert.Equal(backToNative, path.ToNativePath(VFSPathFlavor.Windows));
    }

    [Theory]
    [InlineData("/home/me/a.txt", "vfs:///home/me/a.txt", "/home/me/a.txt")]
    [InlineData("/", "vfs:///", "/")]
    [InlineData(@"/home/me/a\b.txt", @"vfs:///home/me/a\b.txt", @"/home/me/a\b.txt")]
    [InlineData("/home/me/../you", "vfs:///home/you", "/home/you")]
    [InlineData("file:///home/me", "vfs:///home/me", "/home/me")]
    [InlineData("file://localhost/home/me", "vfs:///home/me", "/home/me")]
    public void NativePath_Unix_ConvertsBothWays(string native, string expected, string backToNative)
    {
        Assert.True(VFSPath.TryFromNativePath(native, out var path, VFSPathFlavor.Unix));
        Assert.Equal(expected, path.ToString());
        Assert.Equal(backToNative, path.ToNativePath(VFSPathFlavor.Unix));
    }

    [Theory]
    [InlineData(@"dir\a.txt", VFSPathFlavor.Windows)]
    [InlineData("C:", VFSPathFlavor.Windows)]
    [InlineData("C:dir", VFSPathFlavor.Windows)]
    [InlineData("/home/me", VFSPathFlavor.Windows)]
    [InlineData(@"\\?\C:\dir", VFSPathFlavor.Windows)]
    [InlineData("", VFSPathFlavor.Windows)]
    [InlineData("dir/a.txt", VFSPathFlavor.Unix)]
    [InlineData(@"C:\dir", VFSPathFlavor.Unix)]
    public void TryFromNativePath_RejectsRelativeAndUnsupportedPaths(string native, VFSPathFlavor flavor)
    {
        Assert.False(VFSPath.TryFromNativePath(native, out _, flavor));
    }

    [Fact]
    public void ToNativePath_IsNullWithoutNativePath()
    {
        Assert.Null(VFSPath.Root.ToNativePath(VFSPathFlavor.Windows));
        Assert.Null(VFSPath.Parse("vfs:///home/me").ToNativePath(VFSPathFlavor.Windows));
        Assert.Null(VFSPath.Parse("vfs://server/share").ToNativePath(VFSPathFlavor.Unix));
    }
}
