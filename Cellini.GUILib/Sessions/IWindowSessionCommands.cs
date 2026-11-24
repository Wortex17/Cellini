namespace Cellini.GUILib.Sessions;

/// <summary>
/// What a window can do with windows and sessions. Implemented by the client hosting the windows, one instance per window.
/// </summary>
public interface IWindowSessionCommands
{
    /// <returns>The session of the window</returns>
    Session Session { get; }

    /// <returns>The names of the sessions to offer, see <see cref="ISessionCatalog.GetSessionNames"/></returns>
    IReadOnlyList<string> GetSessionNames();

    /// <summary>
    /// Opens a new window in the window's session, as a copy of the window, slightly offset
    /// </summary>
    void OpenNewWindow();

    /// <summary>
    /// Closes the window's session, keeping its windows, and opens the session <paramref name="selector"/> picks instead.
    /// If that session is open already, its windows come to the front.
    /// </summary>
    void SwitchSession(SessionSelector selector);

    /// <summary>
    /// Opens the session <paramref name="selector"/> picks next to the open ones. If it is open already, its windows come to the front.
    /// </summary>
    void OpenSession(SessionSelector selector);
}
