namespace Cellini.GUILib.Users;

/// <summary>
/// The user as Cellini sees it. Owns the app preferences and the sessions, see docs/SessionsDesign.md.
/// </summary>
/// <remarks>
/// For now there is exactly one Cellini user per <see cref="HostUser"/>, see <see cref="FromHostUser"/>.
/// Several per host user would be subfolders, without changes to the code that asks for these paths.
/// </remarks>
/// <param name="FolderPath">Folder of everything Cellini keeps for the user</param>
public sealed record CelliniUser(string FolderPath)
{
    /// <returns>The file of the app preferences, eg. the theme</returns>
    public string PreferencesFilePath => Path.Combine(FolderPath, "preferences.json");

    /// <returns>The folder holding one folder per session</returns>
    public string SessionsFolderPath => Path.Combine(FolderPath, "sessions");

    /// <returns>The Cellini user of <paramref name="hostUser"/>, kept in <c>Cellini</c> in its config folder</returns>
    public static CelliniUser FromHostUser(HostUser hostUser) => new(Path.Combine(hostUser.ConfigFolderPath, "Cellini"));
}
