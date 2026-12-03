using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Cellini.Core.Preferences;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Sessions;

/// <remarks>
/// Layout below the sessions folder: <c>&lt;name&gt;/session.json</c>, <c>&lt;name&gt;/clients/&lt;kind&gt;/default.json</c> and <c>&lt;name&gt;/clients/&lt;kind&gt;.lock</c>.
/// A temporary session is <c>.temp.&lt;id&gt;/</c> with the lock file <c>.temp.&lt;id&gt;.lock</c> next to it, which every runtime of the session holds open.
/// In read-only mode nothing is written and no lock is taken; a temporary session then only exists in memory.
/// Folders of the earlier implementation's temporary sessions, <c>~temp-…</c>, are no sessions here and are left untouched.
/// </remarks>
public sealed class UserSessionCatalog : IUserSessionCatalog, IDisposable
{
    public IReadOnlyList<UserSession> OpenSessions
    {
        get
        {
            lock (_lock)
                return [.. _openSessions];
        }
    }

    public UserSessionCatalog(RuntimePreferences runtimePreferences, PreferenceLaunchOptions options, IFileSystem fileSystem, IVirtualFileSystem vfs, IPreferenceCodec codec,
        ILoggerFactory loggerFactory)
    {
        _runtimePreferences = runtimePreferences;
        _options = options;
        _sessionsFolderPath = runtimePreferences.User.SessionsFolderPath;
        _environment = new Environment(runtimePreferences.RuntimeSession.IsReadOnly, fileSystem, vfs, codec, options.Overrides, loggerFactory.CreateLogger<PreferenceStore>(), loggerFactory);
        _logger = loggerFactory.CreateLogger<UserSessionCatalog>();
    }

    public IReadOnlyList<string> GetSessionNames()
    {
        var fileSystem = _environment.FileSystem;
        if (!fileSystem.Directory.Exists(_sessionsFolderPath))
            return [];
        return
        [
            .. fileSystem.Directory.GetDirectories(_sessionsFolderPath)
                .Select(fileSystem.Path.GetFileName)
                .OfType<string>()
                .Where(name => UserSessionSelector.IsValidName(name) && !name.StartsWith(LegacyTemporaryPrefix, StringComparison.Ordinal))
                .Order(StringComparer.OrdinalIgnoreCase),
        ];
    }

    public UserSessionSelector GetStartSelector()
    {
        if (_options.Session is { } selector)
            return selector;
        var startWith = _runtimePreferences.App.Get(RuntimePreferences.StartSessionKey);
        if (UserSessionSelector.TryParse(startWith, out var preferred, out _))
            return preferred;
        _logger.LogWarning("The app preference {Key} holds '{Value}', which selects no session, using {Selector}", RuntimePreferences.StartSessionKey.Path, startWith, UserSessionSelector.Last);
        return UserSessionSelector.Last;
    }

    public bool TryOpen(UserSessionSelector selector, [NotNullWhen(true)] out UserSession? session, [NotNullWhen(false)] out string? error)
    {
        session = null;
        lock (_lock)
        {
            var (name, sourceName) = Resolve(selector);
            if (_openSessions.FirstOrDefault(open => open.Name == name) is { } open)
            {
                error = $"The session {open.DisplayName} is already open in this runtime.";
                return false;
            }

            try
            {
                session = name.StartsWith(TemporaryPrefix, StringComparison.Ordinal) ? OpenTemporary(name, sourceName) : OpenNamed(name);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                error = $"The session {name} could not be opened: {exception.Message}";
                _logger.LogError(exception, "Could not open session {SessionName}", name);
                return false;
            }
            _openSessions.Add(session);
        }

        if (!session.IsTemporary && !session.IsReadOnly)
            _runtimePreferences.App.Set(RuntimePreferences.LastSessionKey, session.Name);
        _logger.LogInformation("Opened session {SessionName} ({SessionId}) from {Selector}{ReadOnly}", session.Name, session.Id, selector,
            session.IsReadOnly ? ", read-only" : "");
        error = null;
        return true;
    }

    public bool TryGetOpen(UserSessionSelector selector, [NotNullWhen(true)] out UserSession? session)
    {
        lock (_lock)
        {
            var name = selector.Kind switch
            {
                UserSessionSelectorKind.Named => selector.Name,
                UserSessionSelectorKind.Last => GetLastSessionName(),
                _ => null,
            };
            session = name is null ? null : _openSessions.FirstOrDefault(open => open.Name == name);
            return session is not null;
        }
    }

    public int CleanUpTemporarySessions() => CleanUpTemporarySessions(_environment.FileSystem, _sessionsFolderPath, _logger);

    /// <summary>
    /// Deletes the temporary sessions in <paramref name="sessionsFolderPath"/> no runtime holds any more, and leftovers of crashed ones
    /// </summary>
    /// <remarks>Needs no open preferences, so a runtime can clean up at start before it opens any.</remarks>
    /// <returns>The number of deleted temporary sessions</returns>
    internal static int CleanUpTemporarySessions(IFileSystem fileSystem, string sessionsFolderPath, ILogger logger)
    {
        if (!fileSystem.Directory.Exists(sessionsFolderPath))
            return 0;

        var deletedCount = 0;
        foreach (var folderPath in fileSystem.Directory.GetDirectories(sessionsFolderPath, TemporaryPrefix + "*"))
        {
            var lockPath = folderPath + LockExtension;
            // A folder without its lock file is stale too, eg. its lock was deleted by hand
            using var staleLock = fileSystem.File.Exists(lockPath) ? LockFiles.TryOpenExclusive(fileSystem, lockPath) : null;
            if (fileSystem.File.Exists(lockPath) && staleLock is null)
                continue; // Held by a runtime
            try
            {
                fileSystem.Directory.Delete(folderPath, recursive: true);
                staleLock?.Dispose();
                if (fileSystem.File.Exists(lockPath))
                    fileSystem.File.Delete(lockPath);
                deletedCount++;
                logger.LogDebug("Deleted the stale temporary session {SessionFolder}", folderPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning("Could not delete the stale temporary session {SessionFolder}: {ErrorMessage}", folderPath, exception.Message);
            }
        }

        // A lock file without its folder, eg. left by a crash between creating the two
        foreach (var lockPath in fileSystem.Directory.GetFiles(sessionsFolderPath, TemporaryPrefix + "*" + LockExtension))
        {
            if (fileSystem.Directory.Exists(lockPath[..^LockExtension.Length]))
                continue;
            using (var staleLock = LockFiles.TryOpenExclusive(fileSystem, lockPath))
            {
                if (staleLock is null)
                    continue; // Held by a runtime creating its session right now
            }
            try
            {
                fileSystem.File.Delete(lockPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogDebug("Could not delete the stale lock {LockFile}: {ErrorMessage}", lockPath, exception.Message);
            }
        }

        if (deletedCount > 0)
            logger.LogInformation("Deleted {SessionCount} stale temporary sessions", deletedCount);
        return deletedCount;
    }

    public void LogUnclaimedOverrides()
    {
        List<(string Layer, string Path)> unclaimed = [.. _runtimePreferences.App.GetUnclaimedOverridePaths().Select(path => ("App", path))];
        foreach (var session in OpenSessions)
        {
            unclaimed.AddRange(session.Preferences.Session.GetUnclaimedOverridePaths().Select(path => ($"Session {session.Name}", path)));
            foreach (var kind in _options.Overrides.Client.Keys)
            {
                if (session.GetClient(kind) is { } client)
                    unclaimed.AddRange(client.Preferences.GetUnclaimedOverridePaths().Select(path => ($"Client {kind} of {session.Name}", path)));
            }
        }
        foreach (var (layer, path) in unclaimed)
            _logger.LogWarning("The command line override of {Path} in the {Layer} preferences was used by no preference, eg. a mistyped key", path, layer);
    }

    /// <summary>
    /// Closes every open session
    /// </summary>
    public void Dispose()
    {
        foreach (var session in OpenSessions)
            session.Dispose();
    }

    /// <summary>
    /// The session opened by <c>:last</c> when no session was used yet
    /// </summary>
    public const string DefaultSessionName = "default";

    internal const string TemporaryPrefix = ".temp.";

    /// <summary>
    /// What sessions need to open their stores and clients
    /// </summary>
    internal sealed record Environment(bool IsReadOnly, IFileSystem FileSystem, IVirtualFileSystem Vfs, IPreferenceCodec Codec, PreferenceOverrides Overrides,
        ILogger<PreferenceStore> StoreLogger, ILoggerFactory LoggerFactory);

    /// <returns>The name of the session to open, and for a temporary copy the name of the session it copies</returns>
    /// <remarks>Must be called under the lock.</remarks>
    private (string Name, string? SourceName) Resolve(UserSessionSelector selector)
    {
        return selector.Kind switch
        {
            UserSessionSelectorKind.Named => (selector.Name!, null),
            UserSessionSelectorKind.Last => (GetLastSessionName(), null),
            UserSessionSelectorKind.Temporary => (CreateTemporaryName(), null),
            UserSessionSelectorKind.TemporaryCopy => (CreateTemporaryName(), selector.Name),
            _ => (CreateTemporaryName(), GetLastSessionName()),
        };
    }

    private string GetLastSessionName()
    {
        var last = _runtimePreferences.App.Get(RuntimePreferences.LastSessionKey);
        return last is not null && UserSessionSelector.IsValidName(last) ? last : DefaultSessionName;
    }

    private static string CreateTemporaryName() => TemporaryPrefix + Guid.NewGuid().ToString("N")[..12];

    /// <remarks>Must be called under the lock.</remarks>
    private UserSession OpenNamed(string name)
    {
        var fileSystem = _environment.FileSystem;
        var folderPath = fileSystem.Path.Combine(_sessionsFolderPath, name);
        var filePath = fileSystem.Path.Combine(folderPath, SessionFileName);
        PreferenceStore store;
        if (_environment.IsReadOnly)
        {
            store = PreferenceStore.LoadReadOnly(PreferenceLayer.Session, null, filePath, fileSystem, _environment.StoreLogger, _environment.Codec, _options.Overrides.Session);
        }
        else
        {
            if (!fileSystem.Directory.Exists(folderPath))
            {
                fileSystem.Directory.CreateDirectory(folderPath);
                _logger.LogInformation("Created session {SessionName}", name);
            }
            store = PreferenceStore.Open(PreferenceLayer.Session, null, filePath, fileSystem, _environment.Vfs, _environment.StoreLogger, _environment.Codec, _options.Overrides.Session);
        }
        return new UserSession(name, isTemporary: false, folderPath, sourceFolderPath: null, store, temporaryLock: null, _environment, Close);
    }

    /// <remarks>Must be called under the lock.</remarks>
    private UserSession OpenTemporary(string name, string? sourceName)
    {
        var fileSystem = _environment.FileSystem;
        var sourceFolderPath = sourceName is null ? null : fileSystem.Path.Combine(_sessionsFolderPath, sourceName);
        if (_environment.IsReadOnly)
        {
            // Only in memory, read from the copied session if any
            var store = sourceFolderPath is null
                ? PreferenceStore.CreateInMemory(PreferenceLayer.Session, null, _environment.StoreLogger, _options.Overrides.Session)
                : PreferenceStore.LoadReadOnly(PreferenceLayer.Session, null, fileSystem.Path.Combine(sourceFolderPath, SessionFileName), fileSystem, _environment.StoreLogger,
                    _environment.Codec, _options.Overrides.Session);
            return new UserSession(name, isTemporary: true, folderPath: null, sourceFolderPath, store, temporaryLock: null, _environment, Close);
        }

        var folderPath = fileSystem.Path.Combine(_sessionsFolderPath, name);
        // The lock comes first, so no cleanup takes the session while it is created
        var temporaryLock = LockFiles.CreateShared(fileSystem, folderPath + LockExtension);
        try
        {
            fileSystem.Directory.CreateDirectory(folderPath);
            if (sourceFolderPath is not null && fileSystem.Directory.Exists(sourceFolderPath))
                CopyPreferences(sourceFolderPath, folderPath);
            var store = PreferenceStore.Open(PreferenceLayer.Session, null, fileSystem.Path.Combine(folderPath, SessionFileName), fileSystem, _environment.Vfs,
                _environment.StoreLogger, _environment.Codec, _options.Overrides.Session);
            _logger.LogInformation("Created the temporary session {SessionName}{Copy}", name, sourceName is null ? "" : $" as a copy of {sourceName}");
            return new UserSession(name, isTemporary: true, folderPath, sourceFolderPath, store, temporaryLock, _environment, Close);
        }
        catch
        {
            temporaryLock.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Copies the SessionPreferences and all ClientPreferences of a session, but none of its locks
    /// </summary>
    private void CopyPreferences(string sourceFolderPath, string targetFolderPath)
    {
        var fileSystem = _environment.FileSystem;
        foreach (var sourcePath in fileSystem.Directory.GetFiles(sourceFolderPath, "*.json", SearchOption.AllDirectories))
        {
            var relativePath = fileSystem.Path.GetRelativePath(sourceFolderPath, sourcePath);
            var targetPath = fileSystem.Path.Combine(targetFolderPath, relativePath);
            fileSystem.Directory.CreateDirectory(fileSystem.Path.GetDirectoryName(targetPath)!);
            fileSystem.File.Copy(sourcePath, targetPath);
        }
    }

    private void Close(UserSession session)
    {
        lock (_lock)
            _openSessions.Remove(session);
    }

    private const string SessionFileName = "session.json";
    private const string LockExtension = ".lock";
    private const string LegacyTemporaryPrefix = "~temp-";

    private readonly RuntimePreferences _runtimePreferences;
    private readonly PreferenceLaunchOptions _options;
    private readonly string _sessionsFolderPath;
    private readonly Environment _environment;
    private readonly ILogger<UserSessionCatalog> _logger;
    private readonly Lock _lock = new();
    private readonly List<UserSession> _openSessions = [];
}
