using Cellini.Core.Desktop.Linux;
using Cellini.Core.Desktop.Windows;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Desktop;

/// <summary>
/// Picks the <see cref="IDesktopShell"/> of the running platform
/// </summary>
public static class DesktopShells
{
    /// <returns>The shell of the running platform, <c>null</c> on platforms Cellini does not target</returns>
    public static IDesktopShell? CreateForCurrentPlatform(ILoggerFactory loggerFactory)
    {
        if (OperatingSystem.IsWindows())
            return new WindowsDesktopShell(loggerFactory.CreateLogger<WindowsDesktopShell>());
        if (OperatingSystem.IsLinux())
            return new LinuxDesktopShell(loggerFactory.CreateLogger<LinuxDesktopShell>());
        loggerFactory.CreateLogger(typeof(DesktopShells)).LogWarning("No desktop shell for {OperatingSystem}, files cannot be opened with their default applications", Environment.OSVersion);
        return null;
    }
}
