using System.Diagnostics.CodeAnalysis;
using Cellini.Core.Sessions;
using Cellini.UI.Preferences;
using Cellini.UI.Threading;
using Microsoft.Extensions.Logging;

namespace Cellini.UI.Sessions;

/// <summary>
/// One window of a <see cref="SessionWindows"/>
/// </summary>
/// <param name="Preferences">The window's own preferences, eg. its placement, under <c>window.{Id}.</c> in the ClientPreferences</param>
public sealed record SessionWindow(string Id, UserPreferencesScope Preferences);

/// <summary>
/// The open windows of a <see cref="UserSession"/> in a GUI client. Decides which windows the session keeps when windows close, like browsers do.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Owns the session and its client while open. The client's lock keeps other runtimes from hosting the same session with the same client kind.</item>
/// <item>Each window keeps its preferences in the ClientPreferences under <c>window.{id}.</c>, so the stored windows are found by that prefix.</item>
/// <item>A window closed while the session has other open windows is forgotten, see <see cref="RemoveClosedWindow"/>.</item>
/// <item>The last window closed keeps its preferences and closes the session, so the next start restores it.</item>
/// <item>Closing the session at once keeps all open windows, see <see cref="Close"/>.</item>
/// <item>A temporary session is deleted by the cleanup of a later launch, once no runtime holds it.</item>
/// </list>
/// Not thread-safe; use from the UI thread.
/// </remarks>
public sealed class SessionWindows
{
    public UserSession Session { get; }

    /// <returns>The ClientPreferences of the session's client, shared by its windows, eg. for column layouts and the last placement</returns>
    public UserPreferences ClientPreferences { get; }

    public IReadOnlyList<SessionWindow> OpenWindows => _openWindows;

    /// <summary>
    /// <c>false</c> once the session closed. Closed sessions hand out no windows.
    /// </summary>
    public bool IsOpen { get; private set; } = true;

    /// <summary>
    /// Opens <paramref name="clientKind"/> on <paramref name="session"/> to host its windows. Takes over <paramref name="session"/>, and disposes it if that fails.
    /// </summary>
    /// <param name="clientKind">The client kind of the GUI, eg. <c>avlgui</c></param>
    /// <param name="dispatcher">Raises preference changes on the UI thread; <c>null</c> to raise them on any thread</param>
    /// <param name="error">Why the windows cannot be opened, eg. another runtime hosts them, for users</param>
    public static bool TryOpen(UserSession session, string clientKind, IUIDispatcher? dispatcher, ILogger<SessionWindows> logger,
        [NotNullWhen(true)] out SessionWindows? windows, [NotNullWhen(false)] out string? error)
    {
        windows = null;
        if (!session.TryOpenClient(clientKind, out var client, out error))
        {
            session.Dispose();
            return false;
        }
        windows = new SessionWindows(session, client, new UserPreferences(client.Preferences, dispatcher), logger);
        logger.LogInformation("Opened the windows of session {SessionName} with the client {ClientKind}", session.Name, clientKind);
        return true;
    }

    /// <returns>The windows the session stored, added as open windows. Empty if it stored none.</returns>
    public IReadOnlyList<SessionWindow> RestoreStoredWindows()
    {
        ThrowIfClosed();
        var restored = GetStoredWindowIds()
            .Where(id => _openWindows.All(window => window.Id != id))
            .Select(CreateWindow)
            .ToList();
        _openWindows.AddRange(restored);
        if (restored.Count > 0)
            _logger.LogInformation("Restoring {WindowCount} stored windows of session {SessionName}: {WindowIds}", restored.Count, Session.Name, restored.Select(window => window.Id));
        return restored;
    }

    /// <summary>
    /// Deletes the stored windows that are not open, eg. when the command line replaces them with its own
    /// </summary>
    public void ForgetStoredWindows()
    {
        ThrowIfClosed();
        foreach (var id in GetStoredWindowIds().Where(id => _openWindows.All(window => window.Id != id)))
        {
            _logger.LogInformation("Forgetting the stored window {WindowId} of session {SessionName}", id, Session.Name);
            using var scope = new UserPreferencesScope(ClientPreferences, GetWindowKeyPrefix(id));
            scope.Clear();
        }
    }

    /// <returns>A new open window, without stored preferences</returns>
    public SessionWindow AddNewWindow()
    {
        ThrowIfClosed();
        var window = CreateWindow(Guid.NewGuid().ToString("N")[..WindowIdLength]);
        _openWindows.Add(window);
        _logger.LogDebug("Added the new window {WindowId} to session {SessionName}", window.Id, Session.Name);
        return window;
    }

    /// <summary>
    /// Called after the user closed <paramref name="window"/>. Forgets it, unless it was the session's last open window, which closes the session.
    /// </summary>
    /// <returns>Whether the session closed</returns>
    public bool RemoveClosedWindow(SessionWindow window)
    {
        if (!IsOpen || !_openWindows.Remove(window))
            return false;
        if (_openWindows.Count > 0)
        {
            _logger.LogInformation("Forgetting the closed window {WindowId} of session {SessionName}, {WindowCount} windows stay open", window.Id, Session.Name, _openWindows.Count);
            window.Preferences.Clear();
            window.Preferences.Dispose();
            return false;
        }
        _logger.LogInformation("The last window {WindowId} of session {SessionName} closed, keeping it", window.Id, Session.Name);
        _openWindows.Add(window);
        Close();
        return true;
    }

    /// <summary>
    /// Closes the session, keeping all open windows stored. Closes the client and the session, which releases their locks.
    /// </summary>
    /// <remarks>Close the client windows before, so they can store their last changes.</remarks>
    public void Close()
    {
        if (!IsOpen)
            return;
        IsOpen = false;
        _logger.LogInformation("Closing the windows of session {SessionName}, keeping {WindowCount} windows: {WindowIds}", Session.Name, _openWindows.Count,
            _openWindows.Select(window => window.Id));
        foreach (var window in _openWindows)
            window.Preferences.Dispose();
        _openWindows.Clear();
        ClientPreferences.Dispose();
        _client.Dispose();
        Session.Dispose();
    }

    /// <summary>
    /// Prefix of the keys of every window in the ClientPreferences, followed by the window's id and a dot
    /// </summary>
    public const string WindowKeyPrefix = "window.";

    private const int WindowIdLength = 8;

    private static string GetWindowKeyPrefix(string id) => WindowKeyPrefix + id + ".";

    private SessionWindows(UserSession session, UserSessionClient client, UserPreferences clientPreferences, ILogger<SessionWindows> logger)
    {
        Session = session;
        ClientPreferences = clientPreferences;
        _client = client;
        _logger = logger;
    }

    /// <returns>The ids of the windows with stored preferences, in the order of the store</returns>
    private IEnumerable<string> GetStoredWindowIds()
    {
        return ClientPreferences.GetKeys()
            .Where(key => key.StartsWith(WindowKeyPrefix, StringComparison.Ordinal))
            .Select(key => key[WindowKeyPrefix.Length..])
            .Where(rest => rest.IndexOf('.') > 0)
            .Select(rest => rest[..rest.IndexOf('.')])
            .Distinct();
    }

    private SessionWindow CreateWindow(string id) => new(id, new UserPreferencesScope(ClientPreferences, GetWindowKeyPrefix(id)));

    private void ThrowIfClosed()
    {
        if (!IsOpen)
            throw new InvalidOperationException($"The windows of the session '{Session.DisplayName}' are closed. Open them again with {nameof(TryOpen)}.");
    }

    private readonly UserSessionClient _client;
    private readonly ILogger<SessionWindows> _logger;
    private readonly List<SessionWindow> _openWindows = [];
}
