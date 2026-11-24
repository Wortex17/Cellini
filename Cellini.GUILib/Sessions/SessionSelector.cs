using System.Diagnostics.CodeAnalysis;

namespace Cellini.GUILib.Sessions;

public enum SessionSelectorKind
{
    /// <summary>
    /// A session by its name, created if missing
    /// </summary>
    Named,

    /// <summary>
    /// The session used last, see <see cref="SessionSettings.LastSessionName"/>
    /// </summary>
    Last,

    /// <summary>
    /// A new temporary session, deleted once it closes
    /// </summary>
    Temporary,
}

/// <summary>
/// Picks the session to open, eg. given by <c>--session</c>: a session name, <c>:last</c> or <c>:temp</c>
/// </summary>
/// <param name="Name">The session name if <paramref name="Kind"/> is <see cref="SessionSelectorKind.Named"/>, otherwise <c>null</c></param>
public sealed record SessionSelector(SessionSelectorKind Kind, string? Name)
{
    public const string LastText = ":last";

    public const string TemporaryText = ":temp";

    public static SessionSelector Last { get; } = new(SessionSelectorKind.Last, null);

    public static SessionSelector Temporary { get; } = new(SessionSelectorKind.Temporary, null);

    /// <exception cref="ArgumentException">When <paramref name="name"/> is no valid session name, see <see cref="SessionNames.TryValidate"/></exception>
    public static SessionSelector Named(string name)
        => SessionNames.TryValidate(name, out var error) ? new SessionSelector(SessionSelectorKind.Named, name) : throw new ArgumentException(error, nameof(name));

    /// <summary>
    /// Reads a selector as written by <see cref="ToString"/>, ie. a session name, <c>:last</c> or <c>:temp</c>
    /// </summary>
    public static bool TryParse(string text, [NotNullWhen(true)] out SessionSelector? selector, [NotNullWhen(false)] out string? error)
    {
        selector = null;
        error = null;
        switch (text)
        {
            case LastText:
                selector = Last;
                return true;
            case TemporaryText:
                selector = Temporary;
                return true;
        }
        if (text.StartsWith(SessionNames.SelectorPrefix))
        {
            error = $"Unknown session selector '{text}'. Use a session name, {LastText} or {TemporaryText}.";
            return false;
        }
        if (!SessionNames.TryValidate(text, out error))
            return false;
        selector = new SessionSelector(SessionSelectorKind.Named, text);
        return true;
    }

    public override string ToString() => Kind switch
    {
        SessionSelectorKind.Last => LastText,
        SessionSelectorKind.Temporary => TemporaryText,
        _ => Name!,
    };
}
