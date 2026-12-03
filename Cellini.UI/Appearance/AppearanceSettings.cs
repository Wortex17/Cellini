using Cellini.UI.Preferences;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.UI.Appearance;

/// <summary>
/// App-wide look of the GUI, kept in the <see cref="IUserPreferences"/>. Clients apply it, eg. by switching their framework's theme.
/// </summary>
/// <remarks>
/// Raises <see cref="ObservableObject.PropertyChanged"/> on the thread that changed the preferences, also when they are cleared.
/// </remarks>
public sealed class AppearanceSettings : ObservableObject, IDisposable
{
    /// <summary>
    /// Prefix of every appearance key, eg. to clear them all
    /// </summary>
    public const string KeyPrefix = "appearance.";

    public const string ThemeModeKey = KeyPrefix + "themeMode";

    public ThemeMode ThemeMode
    {
        get => _preferences.TryGetValue<ThemeMode>(ThemeModeKey, out var themeMode) && Enum.IsDefined(themeMode) ? themeMode : ThemeMode.Auto;
        set
        {
            // The default is not stored, so the file only lists what the user changed
            if (value == ThemeMode.Auto)
                _preferences.RemoveValue(ThemeModeKey);
            else
                _preferences.SetValue(ThemeModeKey, value);
        }
    }

    public AppearanceSettings(IUserPreferences preferences)
    {
        _preferences = preferences;
        preferences.Changed += HandlePreferencesChanged;
    }

    public void Dispose()
    {
        _preferences.Changed -= HandlePreferencesChanged;
    }

    private void HandlePreferencesChanged(object? sender, UserPreferencesChangedEventArgs e)
    {
        if (e.Affects(ThemeModeKey))
            OnPropertyChanged(nameof(ThemeMode));
    }

    private readonly IUserPreferences _preferences;
}
