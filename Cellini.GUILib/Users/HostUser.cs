namespace Cellini.GUILib.Users;

/// <summary>
/// The operating system account Cellini runs as
/// </summary>
/// <remarks>
/// Only the bridge to the OS. Cellini code asks the <see cref="CelliniUser"/> for its paths, not the host user.
/// </remarks>
/// <param name="ConfigFolderPath">Root of the account's per-user configuration, ie. <c>%APPDATA%</c> on Windows and <c>~/.config</c> on Linux</param>
public sealed record HostUser(string Name, string ConfigFolderPath)
{
    /// <returns>The account the process runs as</returns>
    public static HostUser Current => new(Environment.UserName, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
}
