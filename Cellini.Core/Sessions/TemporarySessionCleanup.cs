using System.IO.Abstractions;
using Cellini.Core.Preferences;
using Cellini.Core.Users;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Sessions;

/// <summary>
/// Deletes stale temporary sessions when the runtime starts, unless the launch options say otherwise. See design/UserPreferences.md, "Temporary sessions".
/// </summary>
/// <remarks>Opens no preferences, so a runtime that never opens a session writes nothing else.</remarks>
internal sealed class TemporarySessionCleanup(CelliniUser user, PreferenceLaunchOptions options, IFileSystem fileSystem, ILogger<TemporarySessionCleanup> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.ShouldCleanUpTemporarySessions)
        {
            logger.LogDebug("Not cleaning up temporary sessions, as {Reason}", options.CleansUpTemporarySessions is false ? "the command line says so" : "the preferences are read-only");
            return Task.CompletedTask;
        }
        UserSessionCatalog.CleanUpTemporarySessions(fileSystem, user.SessionsFolderPath, logger);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
