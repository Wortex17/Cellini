using System.Diagnostics.CodeAnalysis;

namespace Cellini.GUILib.Preferences;

/// <summary>
/// The part of other <see cref="IUserPreferences"/> whose keys start with a prefix, eg. the settings of one grid.
/// </summary>
/// <remarks>
/// Keys are given without the prefix. <see cref="Clear"/> only removes the keys of this scope.
/// Raises <see cref="Changed"/> for changes of its own keys, and when the parent is cleared. Dispose to stop following the parent.
/// </remarks>
public sealed class UserPreferencesScope : IUserPreferences, IDisposable
{
    public string KeyPrefix { get; }

    public event EventHandler<UserPreferencesChangedEventArgs>? Changed;

    /// <param name="keyPrefix">Prefix of all keys of the scope, usually ending with a dot, eg. <c>context.default.folderContent.</c></param>
    public UserPreferencesScope(IUserPreferences parent, string keyPrefix)
    {
        _parent = parent;
        KeyPrefix = keyPrefix;
        parent.Changed += HandleParentChanged;
    }

    public void Dispose()
    {
        _parent.Changed -= HandleParentChanged;
    }

    public IReadOnlyList<string> GetKeys() => _parent.GetKeys()
        .Where(key => key.StartsWith(KeyPrefix, StringComparison.Ordinal))
        .Select(key => key[KeyPrefix.Length..])
        .ToList();

    public bool TryGetValue<T>(string key, [MaybeNullWhen(false)] out T value) => _parent.TryGetValue(KeyPrefix + key, out value);

    public void SetValue<T>(string key, T value) => _parent.SetValue(KeyPrefix + key, value);

    public bool RemoveValue(string key) => _parent.RemoveValue(KeyPrefix + key);

    public void Clear()
    {
        foreach (var key in GetKeys())
            RemoveValue(key);
    }

    private void HandleParentChanged(object? sender, UserPreferencesChangedEventArgs e)
    {
        if (e.Key is null)
            Changed?.Invoke(this, e);
        else if (e.Key.StartsWith(KeyPrefix, StringComparison.Ordinal))
            Changed?.Invoke(this, new UserPreferencesChangedEventArgs(e.Key[KeyPrefix.Length..]));
    }

    private readonly IUserPreferences _parent;
}
