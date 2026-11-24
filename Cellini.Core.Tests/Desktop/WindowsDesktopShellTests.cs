using Cellini.Core.Desktop.Windows;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.Desktop;

/// <summary>
/// Asks the real Windows shell; does nothing on other platforms. Never opens or reveals anything.
/// </summary>
public class WindowsDesktopShellTests
{
    [Fact]
    public async Task DefaultApplication_KnowsTextFilesButNotPrograms()
    {
        if (!OperatingSystem.IsWindows())
            return;
        var shell = new WindowsDesktopShell(NullLogger<WindowsDesktopShell>.Instance);

        var textApplication = await shell.GetDefaultApplicationAsync(@"C:\any\notes.txt");
        var programApplication = await shell.GetDefaultApplicationAsync(@"C:\any\tool.exe");
        var unknownApplication = await shell.GetDefaultApplicationAsync(@"C:\any\file.cellini-unknown-type");

        Assert.NotNull(textApplication);
        Assert.False(string.IsNullOrWhiteSpace(textApplication.Name));
        // Every application shows some icon in the shell, at least a generic one
        Assert.NotNull(textApplication.Icon);
        Assert.Equal(32, textApplication.Icon.PixelWidth);
        Assert.Null(programApplication);
        Assert.Null(unknownApplication);
    }
}
