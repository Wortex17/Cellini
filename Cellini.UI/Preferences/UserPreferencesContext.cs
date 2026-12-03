namespace Cellini.UI.Preferences;

/// <summary>
/// Where layout preferences apply, eg. the columns of a grid. Each context keeps its own set, under <c>context.{Id}.</c>.
/// </summary>
/// <remarks>
/// Stub: only <see cref="Default"/> is used for now.
/// Later contexts may stand for a paradigm, a Facet or a location, so the same grid can keep different layouts.
/// </remarks>
public sealed record UserPreferencesContext(string Id)
{
    public static UserPreferencesContext Default { get; } = new("default");

    /// <summary>
    /// Prefix of the keys of every context, eg. to clear all layouts
    /// </summary>
    public const string KeyPrefix = "context.";

    /// <returns>The preferences of <paramref name="ownerId"/> in this context, ie. keys under <c>context.{Id}.{ownerId}.</c></returns>
    public UserPreferencesScope CreateScope(IUserPreferences preferences, string ownerId) => new(preferences, $"{KeyPrefix}{Id}.{ownerId}.");
}
