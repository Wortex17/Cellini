using System.Diagnostics.CodeAnalysis;

namespace Cellini.Core.Sessions;

public enum UserSessionSelectorKind
{
    /// <summary>The session of <see cref="UserSessionSelector.Name"/>, created if it does not exist.</summary>
    Named,
    /// <summary>The session used last.</summary>
    Last,
    /// <summary>A new, empty temporary session.</summary>
    Temporary,
    /// <summary>A new temporary session, copied from the session of <see cref="UserSessionSelector.Name"/>.</summary>
    TemporaryCopy,
    /// <summary>A new temporary session, copied from the session used last.</summary>
    TemporaryCopyOfLast,
}

/// <summary>
/// Which UserSession to open: <c>NAME</c>, <c>:last</c>, <c>:temp</c>, <c>:temp:NAME</c> or <c>:temp:last</c>. See design/UserPreferences.md, "Choosing the session".
/// </summary>
/// <param name="Name">The session's name for <see cref="UserSessionSelectorKind.Named"/> and <see cref="UserSessionSelectorKind.TemporaryCopy"/>, else <c>null</c>.</param>
public sealed record UserSessionSelector(UserSessionSelectorKind Kind, string? Name = null)
{
    public const string Syntax = "NAME | :last | :temp | :temp:NAME | :temp:last";

    public static UserSessionSelector Last { get; } = new(UserSessionSelectorKind.Last);

    public static UserSessionSelector Temporary { get; } = new(UserSessionSelectorKind.Temporary);

    /// <exception cref="ArgumentException">When <paramref name="name"/> is no valid session name, see <see cref="IsValidName"/>.</exception>
    public static UserSessionSelector Named(string name)
    {
        if (!IsValidName(name))
            throw new ArgumentException($"'{name}' is no valid session name. Names are file names that do not start with '.' or ':'.", nameof(name));
        return new UserSessionSelector(UserSessionSelectorKind.Named, name);
    }

    /// <returns>Whether <paramref name="name"/> may name a session: a file name that does not start with <c>.</c>, which is reserved for Cellini, or <c>:</c>, which starts a selector</returns>
    public static bool IsValidName(string name)
    {
        return name.Length > 0 && name[0] is not '.' and not ':' && name.Trim() == name
            && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.IndexOfAny(['/', '\\', ':']) < 0;
    }

    /// <param name="error">Why <paramref name="text"/> is no selector, for users</param>
    public static bool TryParse(string text, [NotNullWhen(true)] out UserSessionSelector? selector, [NotNullWhen(false)] out string? error)
    {
        selector = text switch
        {
            LastText => Last,
            TemporaryText => Temporary,
            TemporaryText + ":" + "last" => new UserSessionSelector(UserSessionSelectorKind.TemporaryCopyOfLast),
            _ when text.StartsWith(TemporaryText + ":", StringComparison.Ordinal) && IsValidName(text[(TemporaryText.Length + 1)..])
                => new UserSessionSelector(UserSessionSelectorKind.TemporaryCopy, text[(TemporaryText.Length + 1)..]),
            _ when IsValidName(text) => new UserSessionSelector(UserSessionSelectorKind.Named, text),
            _ => null,
        };
        error = selector is null ? $"'{text}' selects no session. Use {Syntax}." : null;
        return selector is not null;
    }

    public override string ToString() => Kind switch
    {
        UserSessionSelectorKind.Named => Name!,
        UserSessionSelectorKind.Last => LastText,
        UserSessionSelectorKind.Temporary => TemporaryText,
        UserSessionSelectorKind.TemporaryCopy => $"{TemporaryText}:{Name}",
        _ => $"{TemporaryText}:last",
    };

    private const string LastText = ":last";
    private const string TemporaryText = ":temp";
}
