using System.Text.Json.Nodes;

namespace Cellini.Core.Preferences;

/// <summary>
/// The preferences of one layer, eg. the AppPreferences, as one file of values by path. See design/UserPreferences.md.
/// </summary>
/// <remarks>
/// A change is persisted at once: the file is locked for a moment, read again, merged with the paths this store changed, written and unlocked,
/// so the paths other runtimes changed stay untouched. The last writer wins per path.
/// A store that follows its file sees the changes of other runtimes and raises <see cref="Changed"/> for them.
/// Values given on the command line override stored ones for this launch, until they are written. They are never saved.
/// Thread safe. <see cref="Changed"/> may be raised on any thread.
/// </remarks>
public interface IPreferenceStore
{
    PreferenceLayer Layer { get; }

    /// <returns>The client kind of a <see cref="PreferenceLayer.Client"/> store, eg. <c>avlgui</c>; <c>null</c> for the other layers</returns>
    string? ClientKind { get; }

    /// <returns>The file of the store, for diagnostics; <c>null</c> for a store in memory</returns>
    string? FilePath { get; }

    /// <returns>Whether the store keeps changes in memory only and never writes its file</returns>
    bool IsReadOnly { get; }

    /// <summary>
    /// Raised for every path whose value changed, by this store or, for a store that follows its file, by another runtime.
    /// </summary>
    event EventHandler<PreferenceChangedEventArgs>? Changed;

    /// <returns>The value of <paramref name="key"/>: its override, else the stored value, else its default</returns>
    /// <exception cref="ArgumentException">When <paramref name="key"/> belongs to another layer or client kind.</exception>
    T Get<T>(PreferenceKey<T> key);

    /// <summary>
    /// Stores <paramref name="value"/> and persists it at once. Drops the override of the key, so the change takes effect.
    /// </summary>
    /// <exception cref="ArgumentException">When <paramref name="key"/> belongs to another layer or client kind.</exception>
    void Set<T>(PreferenceKey<T> key, T value);

    /// <summary>
    /// Removes the stored value, so the default applies again, and persists that at once.
    /// </summary>
    /// <exception cref="ArgumentException">When <paramref name="key"/> belongs to another layer or client kind.</exception>
    void Reset<T>(PreferenceKey<T> key);

    /// <returns>The paths that have a stored or overridden value</returns>
    IReadOnlyList<string> GetPaths();

    /// <returns>The value at <paramref name="path"/> as JSON, a copy; <c>null</c> if none is stored. For keys only known at runtime, eg. per column.</returns>
    JsonNode? GetRaw(string path);

    /// <summary>
    /// Stores <paramref name="value"/> at <paramref name="path"/>, or removes it if <c>null</c>, and persists that at once.
    /// </summary>
    void SetRaw(string path, JsonNode? value);

    /// <summary>
    /// Removes every stored value of the store and persists that at once, eg. to reset the layer to its defaults.
    /// </summary>
    void Clear();

    /// <returns>The paths given on the command line that were never read or written, eg. to log mistyped overrides after startup</returns>
    IReadOnlyList<string> GetUnclaimedOverridePaths();
}

public sealed class PreferenceChangedEventArgs(string path, bool isExternal) : EventArgs
{
    /// <returns>The path that changed</returns>
    public string Path { get; } = path;

    /// <returns>Whether another runtime changed it, rather than this store</returns>
    public bool IsExternal { get; } = isExternal;
}
