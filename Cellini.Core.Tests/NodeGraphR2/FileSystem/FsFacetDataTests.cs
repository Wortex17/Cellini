using Cellini.Core.NodeGraphR2.FileSystem;
using Cellini.Core.VFS;

namespace Cellini.Core.Tests.NodeGraphR2.FileSystem;

public sealed class FsFacetDataTests
{
    [Theory]
    [InlineData("notes.txt", "TXT File")]
    [InlineData("archive.tar.gz", "GZ File")]
    [InlineData("README", "File")]
    [InlineData("trailing.", "File")]
    public void File_IsDescribedByExtension(string name, string typeDescription)
    {
        using var data = new FsFacetData(new VFSEntry(name, VFSEntryKind.File));

        Assert.Equal(typeDescription, data.TypeDescription);
        Assert.Equal(name, data.DisplayName);
    }

    [Fact]
    public void Directory_IsFileFolder()
    {
        using var data = new FsFacetData(new VFSEntry("dir", VFSEntryKind.Directory));

        Assert.Equal("File folder", data.TypeDescription);
        Assert.True(data.IsContainer);
    }

    [Theory]
    [InlineData(DriveType.Fixed, "", "Local Disk (C:)", "Local Disk")]
    [InlineData(DriveType.Fixed, "Data", "Data (C:)", "Local Disk")]
    [InlineData(DriveType.Network, null, "Network Drive (C:)", "Network Drive")]
    [InlineData(null, "Data", "C:", null)]
    public void Drive_IsNamedByVolumeLabelOrType(DriveType? driveType, string? volumeLabel, string displayName, string? typeDescription)
    {
        using var data = new FsFacetData(new VFSEntry("C:", VFSEntryKind.Drive) { DriveType = driveType, VolumeLabel = volumeLabel });

        Assert.Equal(displayName, data.DisplayName);
        Assert.Equal(typeDescription, data.TypeDescription);
    }

    [Fact]
    public void ReparsePoint_IsLink()
    {
        using var data = new FsFacetData(new VFSEntry("link", VFSEntryKind.Directory) { Attributes = FileAttributes.Directory | FileAttributes.ReparsePoint });

        Assert.True(data.IsLink);
    }
}
