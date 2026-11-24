using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;

namespace Cellini.GUILib.Tests.Preferences;

public sealed class UserPreferencesTests : IDisposable
{
    public void Dispose()
    {
        _directory.Delete(recursive: true);
    }

    [Fact]
    public void SetValue_IsLoadedAgainFromTheFile()
    {
        var preferences = new UserPreferences(_filePath);
        preferences.SetValue("a.number", 42.5);
        preferences.SetValue("a.theme", ThemeMode.Dark);

        var reloadedPreferences = new UserPreferences(_filePath);

        Assert.True(reloadedPreferences.TryGetValue<double>("a.number", out var number));
        Assert.Equal(42.5, number);
        Assert.True(reloadedPreferences.TryGetValue<ThemeMode>("a.theme", out var themeMode));
        Assert.Equal(ThemeMode.Dark, themeMode);
        Assert.Contains("\"Dark\"", File.ReadAllText(_filePath));
    }

    [Fact]
    public void TryGetValue_FailsForMissingKeyAndOtherType()
    {
        var preferences = new UserPreferences();
        preferences.SetValue("text", "not a number");

        Assert.False(preferences.TryGetValue<int>("missing", out _));
        Assert.False(preferences.TryGetValue<int>("text", out _));
    }

    [Fact]
    public void Constructor_StartsEmptyForUnreadableFile()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        File.WriteAllText(_filePath, "{ not json");

        var preferences = new UserPreferences(_filePath);

        Assert.False(preferences.TryGetValue<string>("any", out _));
    }

    [Fact]
    public void Changed_IsRaisedForChangesOnly()
    {
        var preferences = new UserPreferences();
        var changedKeys = new List<string?>();
        preferences.Changed += (_, e) => changedKeys.Add(e.Key);

        preferences.SetValue("a", 1);
        preferences.SetValue("a", 1);
        preferences.SetValue("a", 2);
        preferences.RemoveValue("a");
        preferences.RemoveValue("a");
        preferences.Clear();

        Assert.Equal(["a", "a", "a", null], changedKeys);
    }

    [Fact]
    public void Clear_RemovesValuesFromTheFile()
    {
        var preferences = new UserPreferences(_filePath);
        preferences.SetValue("a", 1);

        preferences.Clear();

        Assert.False(new UserPreferences(_filePath).TryGetValue<int>("a", out _));
    }

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("cellini-preferences-");
    // In a missing folder, as on first start
    private string _filePath => Path.Combine(_directory.FullName, "Cellini", "preferences.json");
}
