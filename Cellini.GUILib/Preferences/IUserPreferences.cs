using System.Diagnostics.CodeAnalysis;

namespace Cellini.GUILib.Preferences;

/// <summary>
/// Key-value store of the user's GUI settings, eg. the theme or column widths.
/// </summary>
/// <remarks>
/// Keys are free-form. Use dotted names grouped by their owner, eg. <c>appearance.themeMode</c>.
/// Values are stored as JSON, so any value <see cref="System.Text.Json.JsonSerializer"/> can round-trip works. Enums are stored by name.
/// Not thread-affine, but <see cref="Changed"/> is raised on the thread that made the change.
/// </remarks>
public interface IUserPreferences
{
    /// <summary>
    /// Raised after a value was set or removed, or after all values were cleared.
    /// Not raised when a value is set to what it already was.
    /// </summary>
    event EventHandler<UserPreferencesChangedEventArgs>? Changed;

    /// <returns>The keys that are set, in no particular order</returns>
    IReadOnlyList<string> GetKeys();

    /// <returns><c>false</c> if the key is not set, or its value cannot be read as <typeparamref name="T"/></returns>
    bool TryGetValue<T>(string key, [MaybeNullWhen(false)] out T value);

    void SetValue<T>(string key, T value);

    /// <returns><c>false</c> if the key was not set</returns>
    bool RemoveValue(string key);

    /// <summary>
    /// Removes all values, ie. every setting falls back to its default
    /// </summary>
    void Clear();
}
