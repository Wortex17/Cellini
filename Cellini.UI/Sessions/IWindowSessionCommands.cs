using Cellini.Core.Graph;
using Cellini.Core.Sessions;

namespace Cellini.UI.Sessions;

/// <summary>
/// What a window can do with windows and sessions. Implemented by the client hosting the windows, one instance per window.
/// </summary>
public interface IWindowSessionCommands
{
    /// <returns>The session of the window</returns>
    UserSession Session { get; }

    /// <returns>The names of the sessions to offer, see <see cref="IUserSessionCatalog.GetSessionNames"/></returns>
    IReadOnlyList<string> GetSessionNames();

    /// <summary>
    /// Opens a new window in the window's session, as a copy of the window, slightly offset.
    /// The new window gets a copy of the browser history, back and forward entries included, so every way to open a new window from a window should come through here.
    /// </summary>
    /// <param name="history">The history to show in the new window, eg. moved to an entry picked from the history; <c>null</c> for the window's own</param>
    void OpenNewWindow(NavigationHistory? history = null);

    /// <summary>
    /// Closes the window's session, keeping its windows, and opens the session <paramref name="selector"/> picks instead.
    /// If that session is open already, its windows come to the front.
    /// </summary>
    void SwitchSession(UserSessionSelector selector);

    /// <summary>
    /// Opens the session <paramref name="selector"/> picks next to the open ones. If it is open already, its windows come to the front.
    /// </summary>
    void OpenSession(UserSessionSelector selector);
}
