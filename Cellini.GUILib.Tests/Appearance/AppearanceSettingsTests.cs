using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;

namespace Cellini.GUILib.Tests.Appearance;

public class AppearanceSettingsTests
{
    [Fact]
    public void ThemeMode_DefaultsToAutoWithoutStoringIt()
    {
        var preferences = new UserPreferences();
        using var appearance = new AppearanceSettings(preferences);

        appearance.ThemeMode = ThemeMode.Dark;
        appearance.ThemeMode = ThemeMode.Auto;

        Assert.Equal(ThemeMode.Auto, appearance.ThemeMode);
        Assert.False(preferences.TryGetValue<ThemeMode>(AppearanceSettings.ThemeModeKey, out _));
    }

    [Fact]
    public void ThemeMode_IgnoresUnknownStoredValue()
    {
        var preferences = new UserPreferences();
        preferences.SetValue(AppearanceSettings.ThemeModeKey, 7);
        using var appearance = new AppearanceSettings(preferences);

        Assert.Equal(ThemeMode.Auto, appearance.ThemeMode);
    }

    [Fact]
    public void ClearingPreferences_ResetsThemeModeAndNotifies()
    {
        var preferences = new UserPreferences();
        using var appearance = new AppearanceSettings(preferences) { ThemeMode = ThemeMode.Light };
        var changedProperties = new List<string?>();
        appearance.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);

        preferences.Clear();

        Assert.Equal(ThemeMode.Auto, appearance.ThemeMode);
        Assert.Equal([nameof(AppearanceSettings.ThemeMode)], changedProperties);
    }
}
