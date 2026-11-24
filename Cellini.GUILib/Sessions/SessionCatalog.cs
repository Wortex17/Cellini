using System.Diagnostics;
using Cellini.GUILib.Users;

namespace Cellini.GUILib.Sessions;

/// <summary>
/// <see cref="ISessionCatalog"/> over the sessions folder of a <see cref="CelliniUser"/>
/// </summary>
public sealed class SessionCatalog : ISessionCatalog
{
    public string SessionsFolderPath { get; }

    public SessionCatalog(CelliniUser user)
    {
        SessionsFolderPath = user.SessionsFolderPath;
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
                    continue;
            }
            using (var windowsLock = Session.TryOpenLockFile(Path.Combine(folderPath, Session.WindowsLockFileName)))
            {
                if (windowsLock is null)
                    continue; // Held by another process
            }
            try
            {
                Directory.Delete(folderPath, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"Could not delete the leftover temporary session '{folderPath}': {exception.Message}");
            }
        }
    }

    private const string TemporaryNamePrefix = "~temp-";

    private Session GetOrCreate(string name, bool isTemporary)
    {
        lock (_lock)
        {
            if (_sessions.TryGetValue(name, out var session))
                return session;
            var folderPath = Path.Combine(SessionsFolderPath, name);
            try
            {
                // Listed from now on, even before anything is stored
                Directory.CreateDirectory(folderPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"Could not create the session folder '{folderPath}': {exception.Message}");
            }
            session = new Session(name, folderPath, isTemporary);
            _sessions.Add(name, session);
            return session;
        }
    }

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Session> _sessions = new(StringComparer.OrdinalIgnoreCase);
}
