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

    [Fact]
    public void SetValue_KeepsWhatOtherInstancesSavedMeanwhile()
    {
        // Two instances on one file stand for two processes, eg. the GUI and the CLI
        var first = new UserPreferences(_filePath);
        var second = new UserPreferences(_filePath);
        var changedKeys = new List<string?>();
        second.Changed += (_, e) => changedKeys.Add(e.Key);

        first.SetValue("a", 1);
        second.SetValue("b", 2);

        var reloaded = new UserPreferences(_filePath);
        Assert.True(reloaded.TryGetValue<int>("a", out var a));
        Assert.Equal(1, a);
        Assert.True(reloaded.TryGetValue<int>("b", out var b));
        Assert.Equal(2, b);
        // The second instance took over the first one's value
        Assert.True(second.TryGetValue<int>("a", out var takenOver));
        Assert.Equal(1, takenOver);
        Assert.Equal(["a", "b"], changedKeys);
    }

    [Fact]
    public void RemoveValue_OnlyRemovesItsOwnKey()
    {
        var first = new UserPreferences(_filePath);
        first.SetValue("a", 1);
        var second = new UserPreferences(_filePath);
        first.SetValue("b", 2);

        second.RemoveValue("a");

        var reloaded = new UserPreferences(_filePath);
        Assert.False(reloaded.TryGetValue<int>("a", out _));
        Assert.True(reloaded.TryGetValue<int>("b", out _));
    }

    [Fact]
    public async Task SetValue_WaitsWhileAnotherProcessHoldsTheFile()
    {
        var preferences = new UserPreferences(_filePath);
        preferences.SetValue("a", 1);
        var lockedFile = new FileStream(_filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var unlock = Task.Delay(TimeSpan.FromMilliseconds(200)).ContinueWith(_ => lockedFile.Dispose());

        preferences.SetValue("b", 2);

        await unlock;
        Assert.True(new UserPreferences(_filePath).TryGetValue<int>("b", out var b));
        Assert.Equal(2, b);
    }

    [Fact]
    public void DeleteFile_RemovesTheFileAndStopsSaving()
    {
        var preferences = new UserPreferences(_filePath);
        preferences.SetValue("a", 1);

        preferences.DeleteFile();
        preferences.SetValue("b", 2);

        Assert.False(File.Exists(_filePath));
        Assert.True(preferences.TryGetValue<int>("b", out _));
    }

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("cellini-preferences-");
    // In a missing folder, as on first start
    private string _filePath => Path.Combine(_directory.FullName, "Cellini", "preferences.json");
}
