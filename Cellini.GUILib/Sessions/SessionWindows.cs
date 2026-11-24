using System.Diagnostics.CodeAnalysis;
using Cellini.GUILib.Preferences;
using Microsoft.Extensions.Logging;

namespace Cellini.GUILib.Sessions;

/// <summary>
/// One window of a <see cref="SessionWindows"/>
/// </summary>
/// <param name="Preferences">The window's own preferences, eg. its placement</param>
public sealed record SessionWindow(string Id, UserPreferences Preferences);

/// <summary>
/// The open windows of a session in a GUI process. Decides which windows the session keeps when windows close, like browsers do.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Holds the session's windows lock while open, so no other GUI process hosts the same session.</item>
/// <item>A window closed while the session has other open windows is forgotten, see <see cref="RemoveClosedWindow"/>.</item>
/// <item>The last window closed keeps its preferences and closes the session, so the next start restores it.</item>
/// <item>Closing the session at once keeps all open windows, see <see cref="Close"/>.</item>
/// <item>A temporary session is deleted once it closes.</item>
/// </list>
/// Not thread-safe; use from the UI thread.
/// </remarks>
public sealed class SessionWindows
{
    public Session Session { get; }

    public IReadOnlyList<SessionWindow> OpenWindows => _openWindows;

    /// <summary>
    /// <c>false</c> once the session closed. Closed sessions hand out no windows.
    /// </summary>
    public bool IsOpen => _windowsLock is not null;

    /// <summary>
    /// Opens the windows of <paramref name="session"/> for this process
    /// </summary>
    /// <returns><c>false</c> with a message if another process hosts the session's windows</returns>
    public static bool TryOpen(Session session, ILogger<SessionWindows> logger, [NotNullWhen(true)] out SessionWindows? windows, [NotNullWhen(false)] out string? error)
    {
        windows = null;
        if (!session.TryLockWindows(out var windowsLock))
        {
            error = $"The session '{session.DisplayName}' is already open in another Cellini process.";
            return false;
        }
        error = null;
        windows = new SessionWindows(session, windowsLock, logger);
        logger.LogInformation("Opened the windows of session {SessionName}", session.Name);
        return true;
    }

    /// <returns>The windows the session stored, added as open windows. Empty if it stored none.</returns>
    public IReadOnlyList<SessionWindow> RestoreStoredWindows()
    {
        ThrowIfClosed();
        var restored = Session.GetStoredClientIds(SessionClientKind.Window)
            .Where(id => _openWindows.All(window => window.Id != id))
            .Select(id => new SessionWindow(id, Session.OpenClientPreferences(SessionClientKind.Window, id)))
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
        foreach (var id in Session.GetStoredClientIds(SessionClientKind.Window).Where(id => _openWindows.All(window => window.Id != id)))
        {
            _logger.LogInformation("Forgetting the stored window {WindowId} of session {SessionName}", id, Session.Name);
            Session.OpenClientPreferences(SessionClientKind.Window, id).DeleteFile();
        }
    }

    /// <returns>A new open window, without stored preferences</returns>
    public SessionWindow AddNewWindow()
    {
        ThrowIfClosed();
        var id = Session.CreateClientId();
        var window = new SessionWindow(id, Session.OpenClientPreferences(SessionClientKind.Window, id));
        _openWindows.Add(window);
        _logger.LogDebug("Added the new window {WindowId} to session {SessionName}", id, Session.Name);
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
            window.Preferences.DeleteFile();
            return false;
        }
        _logger.LogInformation("The last window {WindowId} of session {SessionName} closed, keeping it", window.Id, Session.Name);
        _openWindows.Add(window);
        Close();
        return true;
    }

    /// <summary>
    /// Closes the session, keeping all open windows stored. Releases the windows lock; a temporary session is deleted.
    /// </summary>
    /// <remarks>Close the client windows before, so they can store their last changes.</remarks>
    public void Close()
    {
        if (_windowsLock is null)
            return;
        _windowsLock.Dispose();
        _windowsLock = null;
        if (Session.IsTemporary)
        {
            _logger.LogInformation("Closed the temporary session {SessionName}, deleting it", Session.Name);
            foreach (var window in _openWindows)
                window.Preferences.DeleteFile();
            Session.DeleteFolder();
        }
        else
            _logger.LogInformation("Closed the windows of session {SessionName}, keeping {WindowCount} windows: {WindowIds}", Session.Name, _openWindows.Count, _openWindows.Select(window => window.Id));
        _openWindows.Clear();
    }

    private SessionWindows(Session session, IDisposable windowsLock, ILogger<SessionWindows> logger)
    {
        Session = session;
        _windowsLock = windowsLock;
        _logger = logger;
    }

    private void ThrowIfClosed()
    {
        if (!IsOpen)
            throw new InvalidOperationException($"The windows of the session '{Session.DisplayName}' are closed. Open them again with {nameof(TryOpen)}.");
    }

    private readonly ILogger<SessionWindows> _logger;
    private readonly List<SessionWindow> _openWindows = [];
    private IDisposable? _windowsLock;
}
