using Cellini.GUILib.Preferences;
using Cellini.GUILib.Sessions;
using Cellini.GUILib.Users;
using Cellini.GUILib.Windowing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.GUILib.Tests.Sessions;

public sealed class SessionCatalogTests : IDisposable
{
    public void Dispose()
    {
        _directory.Delete(recursive: true);
    }

    [Fact]
    public void FromHostUser_KeepsEverythingInCelliniFolder()
    {
        var user = CelliniUser.FromHostUser(new HostUser("someone", _directory.FullName));

        Assert.Equal(Path.Combine(_directory.FullName, "Cellini", "preferences.json"), user.PreferencesFilePath);
        Assert.Equal(Path.Combine(_directory.FullName, "Cellini", "sessions"), user.SessionsFolderPath);
    }

    [Fact]
    public void Open_CreatesTheSessionOnceAndListsIt()
    {
        var catalog = new SessionCatalog(_user, NullLoggerFactory.Instance);

        var music = catalog.Open("music");
        catalog.Open("Archive");
        catalog.CreateTemporary();

        Assert.Same(music, catalog.Open("music"));
        Assert.True(Directory.Exists(music.FolderPath));
        Assert.False(music.IsTemporary);
        // Temporary sessions are not listed
        Assert.Equal(["Archive", "music"], catalog.GetSessionNames());
    }

    [Fact]
    public void Open_PicksTheSessionOfTheSelector()
    {
        var catalog = new SessionCatalog(_user, NullLoggerFactory.Instance);

        Assert.Equal("music", catalog.Open(SessionSelector.Named("music"), "other").Name);
        Assert.Equal("other", catalog.Open(SessionSelector.Last, "other").Name);
        Assert.Equal(SessionNames.Default, catalog.Open(SessionSelector.Last, null).Name);
        Assert.Equal(SessionNames.Default, catalog.Open(SessionSelector.Last, "in/valid").Name);
        var temporary = catalog.Open(SessionSelector.Temporary, "other");
        Assert.True(temporary.IsTemporary);
        Assert.StartsWith("~", temporary.Name);
    }

    [Fact]
    public void Open_ThrowsForInvalidName()
    {
        Assert.Throws<ArgumentException>(() => new SessionCatalog(_user, NullLoggerFactory.Instance).Open(":last"));
    }

    [Fact]
    public void DeleteLeftoverTemporarySessions_SkipsSessionsHeldByAnotherProcess()
    {
        // Two catalogs stand for two processes
        var otherCatalog = new SessionCatalog(_user, NullLoggerFactory.Instance);
        var held = otherCatalog.CreateTemporary();
        Assert.True(SessionWindows.TryOpen(held, NullLogger<SessionWindows>.Instance, out var heldWindows, out _));
        var leftover = otherCatalog.CreateTemporary();

        new SessionCatalog(_user, NullLoggerFactory.Instance).DeleteLeftoverTemporarySessions();

        Assert.True(Directory.Exists(held.FolderPath));
        Assert.False(Directory.Exists(leftover.FolderPath));
        heldWindows.Close();
    }

    [Fact]
    public void GetStoredClientIds_KeepsWindowsAndTerminalsApart()
    {
        var session = new SessionCatalog(_user, NullLoggerFactory.Instance).Open("work");
        session.OpenClientPreferences(SessionClientKind.Window, "w1").SetValue("a", 1);
        session.OpenClientPreferences(SessionClientKind.Terminal, "t1").SetValue("a", 1);

        Assert.Equal(["w1"], session.GetStoredClientIds(SessionClientKind.Window));
        Assert.Equal(["t1"], session.GetStoredClientIds(SessionClientKind.Terminal));
        Assert.Throws<ArgumentException>(() => session.OpenClientPreferences(SessionClientKind.Window, "../escape"));
    }

    [Fact]
    public void SessionSettings_StoresStartAndLastSession()
    {
        var preferences = new UserPreferences();
        var settings = new SessionSettings(preferences);
        var catalog = new SessionCatalog(_user, NullLoggerFactory.Instance);

        Assert.Equal(SessionSelector.Last, settings.StartWith);
        settings.StartWith = SessionSelector.Named("music");
        Assert.Equal(SessionSelector.Named("music"), settings.StartWith);
        settings.StartWith = SessionSelector.Last;
        Assert.Empty(preferences.GetKeys());

        settings.MarkAsLast(catalog.Open("music"));
        settings.MarkAsLast(catalog.CreateTemporary());
        Assert.Equal("music", settings.LastSessionName);
    }

    [Fact]
    public void MoveSessionKeys_MovesLayoutsAndLastPlacementToTheSession()
    {
        var appPreferences = new UserPreferences();
        appPreferences.SetValue("appearance.themeMode", "Dark");
        appPreferences.SetValue(WindowPlacementStore.LastPlacementKey, "placement");
        appPreferences.SetValue("context.default.grid.columns.name.width", 120);
        appPreferences.SetValue("context.default.grid.sort", "old");
        var sessionPreferences = new UserPreferences();
        sessionPreferences.SetValue("context.default.grid.sort", "session");

        Assert.True(LegacyPreferencesMigration.HasSessionKeys(appPreferences));
        LegacyPreferencesMigration.MoveSessionKeys(appPreferences, sessionPreferences);

        Assert.Equal(["appearance.themeMode"], appPreferences.GetKeys());
        Assert.False(LegacyPreferencesMigration.HasSessionKeys(appPreferences));
        Assert.True(sessionPreferences.TryGetValue<int>("context.default.grid.columns.name.width", out var width));
        Assert.Equal(120, width);
        Assert.True(sessionPreferences.TryGetValue<string>(WindowPlacementStore.LastPlacementKey, out _));
        // The session's own value wins
        Assert.True(sessionPreferences.TryGetValue<string>("context.default.grid.sort", out var sort));
        Assert.Equal("session", sort);
    }

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("cellini-sessions-");
    private CelliniUser _user => new(Path.Combine(_directory.FullName, "Cellini"));
}
