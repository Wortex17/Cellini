using System.Diagnostics.CodeAnalysis;

namespace Cellini.Core.Sessions;

/// <summary>
/// The UserSessions of the <see cref="Users.CelliniUser"/>: lists them, opens them by selector and cleans up stale temporary sessions.
/// See design/UserPreferences.md, "Choosing the session" and "Temporary sessions".
/// </summary>
/// <remarks>
/// A runtime may open several sessions, but each one at most once. Thread safe.
/// </remarks>
public interface IUserSessionCatalog
{
    /// <returns>The names of the persisted sessions, sorted; temporary sessions are left out</returns>
    IReadOnlyList<string> GetSessionNames();

    /// <returns>The sessions this runtime has open</returns>
    IReadOnlyList<UserSession> OpenSessions { get; }

    /// <returns>The session to open without a selector: <c>--session</c>, else the app preference <c>sessions.startWith</c>, else <c>:last</c></returns>
    UserSessionSelector GetStartSelector();

    /// <summary>
    /// Opens the session <paramref name="selector"/> picks, creating it if needed. A non-temporary session becomes the last session.
    /// </summary>
    /// <param name="error">Why it cannot be opened, eg. this runtime has it open already, for users</param>
    bool TryOpen(UserSessionSelector selector, [NotNullWhen(true)] out UserSession? session, [NotNullWhen(false)] out string? error);

    /// <summary>
    /// Finds the session <paramref name="selector"/> picks among the sessions this runtime has open, eg. to bring it to the front instead of opening it.
    /// </summary>
    /// <returns><c>false</c> if it is not open; always for selectors of new temporary sessions</returns>
    bool TryGetOpen(UserSessionSelector selector, [NotNullWhen(true)] out UserSession? session);

    /// <summary>
    /// Deletes the temporary sessions no runtime holds any more, and leftovers of crashed ones. Never touches a session a runtime holds.
    /// </summary>
    /// <returns>The number of deleted temporary sessions</returns>
    int CleanUpTemporarySessions();

    /// <summary>
    /// Logs the command line overrides that no key claimed, once after startup, eg. mistyped ones
    /// </summary>
    void LogUnclaimedOverrides();
}
