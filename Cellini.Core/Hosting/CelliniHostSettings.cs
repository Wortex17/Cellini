using Microsoft.Extensions.Logging;

namespace Cellini.Core.Hosting;

/// <summary>
/// What a client sets for its runtime when it creates the builder, see <see cref="CelliniHostBuilder.CreateBarebones"/>.
/// </summary>
/// <param name="LoggingDefaults">
/// Defaults of the client for the logging configuration, eg. <c>LogLevel:Avalonia</c>, keyed like the <c>Logging</c> section of an appsettings.json.
/// The command line overrides them, see <see cref="Logging.LoggingCommandLine"/>.
/// </param>
/// <param name="StandardErrorThreshold">Console messages of this level and above go to the standard error.</param>
/// <param name="IsDesktopShellEnabled">
/// Whether the desktop shell of the platform is added, which opens files with their default applications and reveals them in the file manager.
/// <c>false</c> offers browsing actions only, eg. in tests and perf checks, so nothing opens files or file manager windows.
/// </param>
public sealed record CelliniHostSettings(
    IReadOnlyDictionary<string, string?>? LoggingDefaults = null,
    LogLevel StandardErrorThreshold = LogLevel.Error,
    bool IsDesktopShellEnabled = true)
{
    /// <returns>The settings of the desktop app</returns>
    public static CelliniHostSettings Default { get; } = new();
}
