using Cellini.Core.Desktop.Linux;

namespace Cellini.Core.Tests.Desktop;

public class LinuxDesktopEntryTests
{
    [Fact]
    public void TryParse_ReadsMainGroupOnly()
    {
        var entry = LinuxDesktopEntry.TryParse("""
            [Desktop Entry]
            # A comment
            Name=Text Editor
            Name[de]=Texteditor
            Exec=gedit %U

            [Desktop Action new-window]
            Name=New Window
            Exec=gedit --new-window
            """);

        Assert.NotNull(entry);
        Assert.Equal("Text Editor", entry.Name);
        Assert.Equal("gedit %U", entry.Exec);
    }

    [Fact]
    public void TryParse_WithoutExec_IsNull()
    {
        Assert.Null(LinuxDesktopEntry.TryParse("[Desktop Entry]\nName=Broken\n"));
    }

    [Fact]
    public void CommandLines_ListCode_TakesAllFiles()
    {
        var entry = new LinuxDesktopEntry("Player", "vlc --started-from-file %F");

        var commandLines = entry.CreateCommandLines(["/a/1.mp3", "/a/2.mp3"]);

        Assert.Equal([["vlc", "--started-from-file", "/a/1.mp3", "/a/2.mp3"]], commandLines);
    }

    [Fact]
    public void CommandLines_SingleCode_StartsOncePerFile()
    {
        var entry = new LinuxDesktopEntry("Viewer", "viewer %u");

        var commandLines = entry.CreateCommandLines(["/a/1.png", "/a/my 2.png"]);

        Assert.Equal([["viewer", "file:///a/1.png"], ["viewer", "file:///a/my%202.png"]], commandLines);
    }

    [Fact]
    public void CommandLines_QuotingAndOtherCodes()
    {
        var entry = new LinuxDesktopEntry("My App", "\"/opt/my app/run\" --name %c %i --percent=100%% %f", "/usr/share/applications/my.desktop");

        var commandLines = entry.CreateCommandLines(["/a/b.txt"]);

        Assert.Equal([["/opt/my app/run", "--name", "My App", "--percent=100%", "/a/b.txt"]], commandLines);
    }

    [Fact]
    public void CommandLines_WithoutFileCode_StartsOnceWithoutFiles()
    {
        var entry = new LinuxDesktopEntry("Tool", "tool --gui");

        var commandLines = entry.CreateCommandLines(["/a/b.txt", "/a/c.txt"]);

        Assert.Equal([["tool", "--gui"]], commandLines);
    }

    [Fact]
    public void SplitExec_ResolvesEscapesInQuotes()
    {
        Assert.Equal(["sh", "-c", "echo \"$HOME\""], LinuxDesktopEntry.SplitExec("sh -c \"echo \\\"\\$HOME\\\"\""));
    }
}
