using Cellini.GUILib.Preferences;

namespace Cellini.GUILib.Sessions;

/// <summary>
/// App preferences about sessions: which session to start with, and which one was used last
/// </summary>
public sealed class SessionSettings(IUserPreferences appPreferences)
{
    public const string StartWithKey = "sessions.startWith";

    public const string LastSessionNameKey = "sessions.last";

    /// <summary>
    /// The session to open when the command line names none. <see cref="SessionSelector.Last"/> if nothing valid is stored.
    /// </summary>
    public SessionSelector StartWith
    {
        get => appPreferences.TryGetValue<string>(StartWithKey, out var text) && SessionSelector.TryParse(text, out var selector, out _) ? selector : SessionSelector.Last;
        set
        {
            // The default is not stored, so the file only lists what the user changed
            if (value.Kind == SessionSelectorKind.Last)
                appPreferences.RemoveValue(StartWithKey);
            else
                appPreferences.SetValue(StartWithKey, value.ToString());
        }
    }

    /// <summary>
    /// The session <see cref="SessionSelector.Last"/> picks, ie. the one of the window that had the focus last. Never a temporary session.
    /// </summary>
    public string? LastSessionName
    {
        get => appPreferences.TryGetValue<string>(LastSessionNameKey, out var name) ? name : null;
        set
        {
            if (value is null)
                appPreferences.RemoveValue(LastSessionNameKey);
            else
                appPreferences.SetValue(LastSessionNameKey, value);
        }
    }

    /// <summary>
    /// Sets <see cref="LastSessionName"/> to <paramref name="session"/>, unless it is temporary
    /// </summary>
    public void MarkAsLast(Session session)
    {
        if (!session.IsTemporary)
            LastSessionName = session.Name;
    }
}
