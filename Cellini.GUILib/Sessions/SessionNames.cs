using System.Diagnostics.CodeAnalysis;

namespace Cellini.GUILib.Sessions;

/// <summary>
/// Rules for session names. A name is also the session's folder name, so it must be valid on Windows and Linux.
/// </summary>
public static class SessionNames
{
    /// <summary>
    /// The session used when nothing else is chosen
    /// </summary>
    public const string Default = "default";

    public const int MaxLength = 64;

    /// <summary>
    /// Names starting with it are selectors, see <see cref="SessionSelector"/>
    /// </summary>
    public const char SelectorPrefix = ':';

    /// <summary>
    /// Names starting with it are reserved for Cellini, eg. for temporary sessions
    /// </summary>
    public const char ReservedPrefix = '~';

    /// <returns><c>false</c> with a message if <paramref name="name"/> cannot name a session</returns>
    public static bool TryValidate(string name, [NotNullWhen(false)] out string? error)
    {
        error = null;
        if (name.Length == 0)
            error = "A session name must not be empty.";
        else if (name.Length > MaxLength)
            error = $"The session name '{name}' is longer than {MaxLength} characters.";
        else if (name[0] == SelectorPrefix)
            error = $"The session name '{name}' must not start with '{SelectorPrefix}', which marks selectors like {SessionSelector.LastText}.";
        else if (name[0] == ReservedPrefix)
            error = $"The session name '{name}' must not start with '{ReservedPrefix}', which is reserved for Cellini.";
        else if (name.IndexOfAny(InvalidCharacters) >= 0 || name.Any(char.IsControl))
            error = $"The session name '{name}' must not contain any of {string.Join(" ", InvalidCharacters)} or control characters.";
        else if (name.EndsWith('.') || name.EndsWith(' ') || name.StartsWith(' '))
            error = $"The session name '{name}' must not start with a space or end with a dot or space.";
        else if (IsReservedWindowsName(name))
            error = $"The session name '{name}' is reserved on Windows.";
        return error is null;
    }

    private static bool IsReservedWindowsName(string name)
    {
        // Also reserved with an extension, eg. "nul.txt"
        var baseName = name.Split('.')[0].TrimEnd();
        return ReservedWindowsNames.Contains(baseName, StringComparer.OrdinalIgnoreCase);
    }

    // Invalid in file names on Windows; '/' also on Linux
    private static readonly char[] InvalidCharacters = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    private static readonly string[] ReservedWindowsNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];
}
