using System.Diagnostics.CodeAnalysis;
using Cellini.Core.Preferences;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Sessions;

/// <summary>
/// A persisted session, continued across launches, like a Firefox profile; or a temporary one. Opened by <see cref="IUserSessionCatalog"/>.
/// Carries its SessionPreferences and the ClientPreferences of the clients the runtime opened on it. See design/UserPreferences.md, "UserSession".
/// </summary>
/// <remarks>
/// Disposing it closes it in this runtime: releases its temporary session lock and its clients, and stops following its files.
/// </remarks>
public sealed class UserSession : IDisposable
{
    /// <summary>
    /// The persisted id of the session, kept in its SessionPreferences. A copy gets a fresh one.
    /// </summary>
    public static readonly PreferenceKey<Guid?> SessionIdKey = new(PreferenceLayer.Session, "session.id", null);

    /// <returns>The name of the session, eg. <c>default</c>, or <c>.temp.3f2a9c</c> for a temporary one</returns>
    public string Name { get; }

    public Guid Id { get; }

    public bool IsTemporary { get; }

    /// <returns>The folder of the session; <c>null</c> for a temporary session in read-only mode, which only exists in memory</returns>
    public string? FolderPath { get; }

    public bool IsReadOnly { get; }

    public string DisplayName => IsTemporary ? "Temporary session" : Name;

    /// <returns>The SessionPreferences and the ClientPreferences of the opened clients, aka <c>Preferences.Session</c> and <c>Preferences.Client(kind)</c></returns>
    public SessionPreferences Preferences { get; }

    public bool IsDisposed { get; private set; }

    internal UserSession(string name, bool isTemporary, string? folderPath, string? sourceFolderPath, PreferenceStore sessionStore, IDisposable? temporaryLock,
        UserSessionCatalog.Environment environment, Action<UserSession> close)
    {
        Name = name;
        IsTemporary = isTemporary;
        FolderPath = folderPath;
        IsReadOnly = environment.IsReadOnly;
        _sourceFolderPath = sourceFolderPath;
        _sessionStore = sessionStore;
        _temporaryLock = temporaryLock;
        _environment = environment;
        _close = close;
        _logger = environment.LoggerFactory.CreateLogger<UserSession>();
        Preferences = new SessionPreferences(sessionStore, this);

        if (sessionStore.Get(SessionIdKey) is { } id && !isTemporary)
        {
            Id = id;
        }
        else
        {
            // A temporary copy keeps the source's id in its file, but is a session of its own
            Id = Guid.NewGuid();
            sessionStore.Set(SessionIdKey, Id);
        }
    }

    /// <summary>
    /// Opens the client kind on this session, eg. <c>avlgui</c>, with its ClientPreferences, and locks it, so no other runtime runs this session with the same client kind.
    /// </summary>
    /// <remarks>A read-only session takes no lock, so it may run a session another runtime has open.</remarks>
    /// <param name="error">Why the client kind cannot be opened, eg. another runtime runs it, for users</param>
    /// <exception cref="ArgumentException">When <paramref name="clientKind"/> is no valid name.</exception>
    /// <exception cref="ObjectDisposedException">When the session was closed.</exception>
    public bool TryOpenClient(string clientKind, [NotNullWhen(true)] out UserSessionClient? client, [NotNullWhen(false)] out string? error)
    {
        if (!UserSessionSelector.IsValidName(clientKind))
            throw new ArgumentException($"'{clientKind}' is no valid client kind. Client kinds are file names, eg. avlgui.", nameof(clientKind));
        client = null;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            if (_clients.ContainsKey(clientKind))
            {
                error = $"The session {DisplayName} is already open with the client {clientKind} in this runtime.";
                return false;
            }

            var fileSystem = _environment.FileSystem;
            IDisposable? clientLock = null;
            PreferenceStore store;
            if (IsReadOnly)
            {
                // Read the session's own client file, or the one of the session it copies
                var folderPath = FolderPath ?? _sourceFolderPath;
                store = folderPath is null
                    ? PreferenceStore.CreateInMemory(PreferenceLayer.Client, clientKind, _environment.StoreLogger, _environment.Overrides.ForClient(clientKind))
                    : PreferenceStore.LoadReadOnly(PreferenceLayer.Client, clientKind, GetClientFilePath(folderPath, clientKind), fileSystem, _environment.StoreLogger,
                        _environment.Codec, _environment.Overrides.ForClient(clientKind));
            }
            else
            {
                clientLock = LockFiles.TryOpenExclusive(fileSystem, fileSystem.Path.Combine(FolderPath!, ClientsFolderName, clientKind + ".lock"));
                if (clientLock is null)
                {
                    error = $"The session {DisplayName} is already running with the client {clientKind} in another process.";
                    _logger.LogInformation("Could not open the client {ClientKind} on session {SessionName}, another process runs it", clientKind, Name);
                    return false;
                }
                store = PreferenceStore.Open(PreferenceLayer.Client, clientKind, GetClientFilePath(FolderPath!, clientKind), fileSystem, _environment.Vfs,
                    _environment.StoreLogger, _environment.Codec, _environment.Overrides.ForClient(clientKind));
            }
            client = new UserSessionClient(clientKind, store, clientLock, closed => CloseClient(closed));
            _clients.Add(clientKind, client);
        }
        _logger.LogInformation("Opened the client {ClientKind} on session {SessionName}", clientKind, Name);
        error = null;
        return true;
    }

    /// <returns>The opened client of <paramref name="clientKind"/>, or <c>null</c></returns>
    public UserSessionClient? GetClient(string clientKind)
    {
        lock (_lock)
            return _clients.GetValueOrDefault(clientKind);
    }

    /// <summary>
    /// Closes the session in this runtime, with its clients
    /// </summary>
    public void Dispose()
    {
        UserSessionClient[] clients;
        lock (_lock)
        {
            if (IsDisposed)
                return;
            IsDisposed = true;
            clients = [.. _clients.Values];
        }
        foreach (var client in clients)
            client.Dispose();
        _sessionStore.Dispose();
        _temporaryLock?.Dispose();
        _close(this);
        _logger.LogInformation("Closed session {SessionName}", Name);
    }

    internal const string ClientsFolderName = "clients";

    private static string GetClientFilePath(string sessionFolderPath, string clientKind)
    {
        return Path.Combine(sessionFolderPath, ClientsFolderName, clientKind, "default.json");
    }

    private void CloseClient(UserSessionClient client)
    {
        lock (_lock)
        {
            if (_clients.GetValueOrDefault(client.Kind) == client)
                _clients.Remove(client.Kind);
        }
        _logger.LogDebug("Closed the client {ClientKind} on session {SessionName}", client.Kind, Name);
    }

    private readonly string? _sourceFolderPath;
    private readonly PreferenceStore _sessionStore;
    private readonly IDisposable? _temporaryLock;
    private readonly UserSessionCatalog.Environment _environment;
    private readonly Action<UserSession> _close;
    private readonly ILogger<UserSession> _logger;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, UserSessionClient> _clients = [];
}

/// <summary>
/// The preferences of one <see cref="UserSession"/>: its SessionPreferences and the ClientPreferences of the clients opened on it.
/// </summary>
public sealed class SessionPreferences
{
    /// <returns>The SessionPreferences, <c>session.json</c></returns>
    public IPreferenceStore Session { get; }

    internal SessionPreferences(IPreferenceStore session, UserSession owner)
    {
        Session = session;
        _owner = owner;
    }

    /// <returns>The ClientPreferences of <paramref name="clientKind"/>, eg. <c>avlgui</c></returns>
    /// <exception cref="InvalidOperationException">When this runtime did not open <paramref name="clientKind"/> on the session, see <see cref="UserSession.TryOpenClient"/>.</exception>
    public IPreferenceStore Client(string clientKind)
    {
        return _owner.GetClient(clientKind)?.Preferences
            ?? throw new InvalidOperationException($"The client {clientKind} is not open on session {_owner.Name} in this runtime. Open it with {nameof(UserSession.TryOpenClient)} first.");
    }

    private readonly UserSession _owner;
}

/// <summary>
/// A client kind opened on a <see cref="UserSession"/>, eg. the GUI. Holds its lock while open. Disposing it closes it.
/// </summary>
public sealed class UserSessionClient : IDisposable
{
    /// <returns>The client kind, eg. <c>avlgui</c></returns>
    public string Kind { get; }

    /// <returns>The ClientPreferences of the client kind in the session</returns>
    public IPreferenceStore Preferences => _store;

    internal UserSessionClient(string kind, PreferenceStore store, IDisposable? clientLock, Action<UserSessionClient> close)
    {
        Kind = kind;
        _store = store;
        _clientLock = clientLock;
        _close = close;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
            return;
        _store.Dispose();
        _clientLock?.Dispose();
        _close(this);
    }

    private readonly PreferenceStore _store;
    private readonly IDisposable? _clientLock;
    private readonly Action<UserSessionClient> _close;
    private int _isDisposed;
}
