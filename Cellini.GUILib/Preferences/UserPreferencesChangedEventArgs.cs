namespace Cellini.GUILib.Preferences;

public sealed class UserPreferencesChangedEventArgs(string? key) : EventArgs
{
    /// <summary>
    /// The key that was set or removed. <c>null</c> if all values were cleared.
    /// </summary>
    public string? Key { get; } = key;

    /// <returns><c>true</c> if the change may have affected <paramref name="candidateKey"/></returns>
    public bool Affects(string candidateKey) => Key is null || Key == candidateKey;
}
