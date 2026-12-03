namespace Cellini.Core.Preferences;

/// <summary>
/// The layer a preference lives in. Every preference lives in exactly one, see design/UserPreferences.md.
/// </summary>
public enum PreferenceLayer
{
    /// <summary>AppPreferences: the app on this machine for this host user, shared by all its runtimes and sessions.</summary>
    App,
    /// <summary>SessionPreferences: one UserSession, shared by the runtimes and clients running it.</summary>
    Session,
    /// <summary>ClientPreferences: one client kind of one UserSession, eg. the GUI with all its windows.</summary>
    Client,
}
