namespace Cellini.Core.Users;

/// <summary>
/// The operating system user Cellini runs as: its name and config folder, eg. <c>%APPDATA%</c> or <c>~/.config</c>. See design/UserPreferences.md, "Users".
/// </summary>
public sealed record HostUser(string Name, string ConfigFolderPath)
{
    /// <returns>The user running this process</returns>
    public static HostUser Current => new(Environment.UserName, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
}
