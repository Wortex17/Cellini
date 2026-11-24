namespace Cellini.GUILib.Sessions;

/// <summary>
/// The sessions of a Cellini user, one folder each. Hands out one <see cref="Session"/> instance per session.
/// </summary>
public interface ISessionCatalog
{
    /// <returns>The names of the sessions that exist, without temporary ones, sorted</returns>
    IReadOnlyList<string> GetSessionNames();

    /// <summary>
    /// Gets the session named <paramref name="name"/>, and creates its folder if it does not exist yet
    /// </summary>
    /// <exception cref="ArgumentException">When <paramref name="name"/> is no valid session name, see <see cref="SessionNames.TryValidate"/></exception>
    Session Open(string name);

    /// <summary>
    /// Creates a new temporary session. It is deleted once its windows closed, see <see cref="SessionWindows.Close"/>.
    /// </summary>
    Session CreateTemporary();

    /// <summary>
    /// Gets the session <paramref name="selector"/> picks
    /// </summary>
    /// <param name="lastSessionName">The session <see cref="SessionSelector.Last"/> picks; <c>null</c> or invalid for <see cref="SessionNames.Default"/></param>
    Session Open(SessionSelector selector, string? lastSessionName);

    /// <summary>
    /// Deletes temporary sessions that were not deleted when they closed, eg. after a crash. Skips those another process still holds.
    /// </summary>
    void DeleteLeftoverTemporarySessions();
}
