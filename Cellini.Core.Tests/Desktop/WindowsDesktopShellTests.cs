using Cellini.Core.Assets;
using Cellini.Core.Desktop.Windows;
using Cellini.Core.Imaging;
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
        using var assets = new AssetServer(NullLogger<AssetServer>.Instance);
        var shell = new WindowsDesktopShell(NullLogger<WindowsDesktopShell>.Instance, assets);

        var textApplication = await shell.GetDefaultApplicationAsync(@"C:\any\notes.txt");
        var programApplication = await shell.GetDefaultApplicationAsync(@"C:\any\tool.exe");
        var unknownApplication = await shell.GetDefaultApplicationAsync(@"C:\any\file.cellini-unknown-type");

        Assert.NotNull(textApplication);
        Assert.False(string.IsNullOrWhiteSpace(textApplication.Name));
        // Every application shows some icon in the shell, at least a generic one
        Assert.NotNull(textApplication.Icon);
        Assert.True((await assets.FetchAsync(textApplication.Icon)).TryGetDataAs<EncodedImage>(out var icon));
        Assert.Equal(32, icon.PixelWidth);
        Assert.Null(programApplication);
        Assert.Null(unknownApplication);

        // The icons go with the shell
        shell.Dispose();
        Assert.False(assets.Contains(textApplication.Icon));
    }
}
