namespace Cellini.Core.Preferences;

/// <summary>
/// A declared preference: its layer, its path in the file of the layer, and its default value. Immutable.
/// </summary>
/// <remarks>
/// Values are primitives, structs, or lists and dictionaries of these, anything that maps easily to JSON.
/// A key of the <see cref="PreferenceLayer.Client"/> layer also names its client kind, eg. <c>avlgui</c>,
/// so the preferences of another kind are only reached by asking for that kind explicitly.
/// </remarks>
/// <typeparam name="T">The type of the value.</typeparam>
public sealed record PreferenceKey<T>
{
    public PreferenceLayer Layer { get; }

    /// <returns>The client kind of a <see cref="PreferenceLayer.Client"/> key, eg. <c>avlgui</c>; <c>null</c> for the other layers</returns>
    public string? ClientKind { get; }

    /// <returns>The path of the value in the file of its layer, eg. <c>appearance.themeMode</c>. Saving merges per path.</returns>
    public string Path { get; }

    /// <returns>The value when none is stored, or the stored one cannot be read as <typeparamref name="T"/></returns>
    public T DefaultValue { get; }

    /// <exception cref="ArgumentException">When <paramref name="path"/> is empty, or <paramref name="layer"/> is <see cref="PreferenceLayer.Client"/>.</exception>
    public PreferenceKey(PreferenceLayer layer, string path, T defaultValue)
    {
        if (layer == PreferenceLayer.Client)
            throw new ArgumentException($"The key '{path}' is a client preference, which names its client kind. Use {nameof(ForClient)}.", nameof(layer));
        Layer = layer;
        Path = ValidatePath(path);
        DefaultValue = defaultValue;
    }

    private PreferenceKey(string clientKind, string path, T defaultValue)
    {
        Layer = PreferenceLayer.Client;
        ClientKind = clientKind;
        Path = ValidatePath(path);
        DefaultValue = defaultValue;
    }

    /// <returns>A key of the ClientPreferences of <paramref name="clientKind"/>, eg. <c>avlgui</c></returns>
    /// <exception cref="ArgumentException">When <paramref name="clientKind"/> or <paramref name="path"/> is empty.</exception>
    public static PreferenceKey<T> ForClient(string clientKind, string path, T defaultValue)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientKind);
        return new PreferenceKey<T>(clientKind, path, defaultValue);
    }

    public override string ToString() => ClientKind is null ? $"{Layer}:{Path}" : $"{Layer}:{ClientKind}:{Path}";

    private static string ValidatePath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return path;
    }
}
