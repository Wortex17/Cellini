using Cellini.GUILib.Users;
using Microsoft.Extensions.Logging;

namespace Cellini.GUILib.Sessions;

/// <summary>
/// <see cref="ISessionCatalog"/> over the sessions folder of a <see cref="CelliniUser"/>
/// </summary>
public sealed class SessionCatalog : ISessionCatalog
{
    public string SessionsFolderPath { get; }

    /// <param name="loggerFactory">Also creates the loggers of the sessions and their preferences</param>
    public SessionCatalog(CelliniUser user, ILoggerFactory loggerFactory)
    {
        SessionsFolderPath = user.SessionsFolderPath;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<SessionCatalog>();
        _logger.LogDebug("Using the sessions in {SessionsFolderPath}", SessionsFolderPath);
    }

    public IReadOnlyList<string> GetSessionNames()
    {
        if (!Directory.Exists(SessionsFolderPath))
            return [];
        return Directory.GetDirectories(SessionsFolderPath)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name => SessionNames.TryValidate(name, out _))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public Session Open(string name)
    {
        if (!SessionNames.TryValidate(name, out var error))
            throw new ArgumentException(error, nameof(name));
        return GetOrCreate(name, isTemporary: false);
    }

    public Session CreateTemporary() => GetOrCreate(TemporaryNamePrefix + Session.CreateClientId()[..12], isTemporary: true);

    public Session Open(SessionSelector selector, string? lastSessionName) => selector.Kind switch
    {
        SessionSelectorKind.Named => Open(selector.Name!),
        SessionSelectorKind.Temporary => CreateTemporary(),
        _ => Open(lastSessionName is not null && SessionNames.TryValidate(lastSessionName, out _) ? lastSessionName : SessionNames.Default),
    };

    public void DeleteLeftoverTemporarySessions()
    {
        if (!Directory.Exists(SessionsFolderPath))
            return;
        foreach (var folderPath in Directory.GetDirectories(SessionsFolderPath, TemporaryNamePrefix + "*"))
        {
            var name = Path.GetFileName(folderPath);
            lock (_lock)
            {
                // Held by this process
                if (_sessions.ContainsKey(name))
                {
                    _logger.LogTrace("Keeping the temporary session {SessionName}, as it is open in this process", name);
                    continue;
                }
            }
            using (var windowsLock = Session.TryOpenLockFile(Path.Combine(folderPath, Session.WindowsLockFileName)))
            {
                if (windowsLock is null)
                {
                    _logger.LogDebug("Keeping the temporary session {SessionName}, as it is open in another process", name);
                    continue;
                }
            }
            try
            {
                Directory.Delete(folderPath, recursive: true);
                _logger.LogInformation("Deleted the leftover temporary session {SessionName}", name);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("Could not delete the leftover temporary session at {FolderPath}: {ErrorMessage}", folderPath, exception.Message);
            }
        }
    }

    private const string TemporaryNamePrefix = "~temp-";

    private Session GetOrCreate(string name, bool isTemporary)
    {
        lock (_lock)
        {
            if (_sessions.TryGetValue(name, out var session))
            {
                _logger.LogTrace("Session {SessionName} is loaded already", name);
                return session;
            }
            var folderPath = Path.Combine(SessionsFolderPath, name);
            var isNew = !Directory.Exists(folderPath);
            try
            {
                // Listed from now on, even before anything is stored
                Directory.CreateDirectory(folderPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("Could not create the folder of session {SessionName} at {FolderPath}: {ErrorMessage}", name, folderPath, exception.Message);
            }
            if (isTemporary)
                _logger.LogInformation("Created the temporary session {SessionName}", name);
            else if (isNew)
                _logger.LogInformation("Created the session {SessionName}", name);
            else
                _logger.LogDebug("Loaded the session {SessionName}", name);
            session = new Session(name, folderPath, isTemporary, _loggerFactory);
            _sessions.Add(name, session);
            return session;
        }
    }

    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<SessionCatalog> _logger;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Session> _sessions = new(StringComparer.OrdinalIgnoreCase);
}
