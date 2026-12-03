namespace Cellini.Core.Users;

/// <summary>
/// A Cellini profile, usually mapped directly to the <see cref="HostUser"/>. Holds the AppPreferences and the sessions in its folder.
/// See design/UserPreferences.md, "Users" and "Files".
/// </summary>
/// <param name="FolderPath">The folder of the AppPreferences, eg. <c>%APPDATA%/Cellini</c>.</param>
public sealed record CelliniUser(string FolderPath)
{
    /// <returns>The file of the AppPreferences, <c>app.json</c></returns>
    public string AppPreferencesFilePath => Path.Combine(FolderPath, "app.json");

    /// <returns>The folder of the UserSessions, <c>sessions</c></returns>
    public string SessionsFolderPath => Path.Combine(FolderPath, "sessions");

    /// <returns>The profile in the config folder of <paramref name="hostUser"/>, eg. <c>%APPDATA%/Cellini</c> or <c>~/.config/Cellini</c></returns>
    public static CelliniUser FromHostUser(HostUser hostUser) => new(Path.Combine(hostUser.ConfigFolderPath, "Cellini"));
}
