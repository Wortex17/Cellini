using System.IO.Abstractions;
using Cellini.Core.Preferences;
using Cellini.Core.Sessions;
using Cellini.Core.Users;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.Sessions;

// A profile in a temporary folder on disk, as the locks rely on real file sharing. Each catalog stands for one runtime.
public sealed class UserSessionCatalogTests : IDisposable
{
    [Fact]
    public void NamedSession_IsCreatedWithAnId_KeptAcrossRuntimes_AndBecomesTheLast()
    {
        Guid id;
        using (var first = CreateRuntime())
        {
            var session = Open(first, "music");
            id = session.Id;
            Assert.True(File.Exists(Path.Combine(_user.SessionsFolderPath, "music", "session.json")));
        }

        using var second = CreateRuntime();
        var reopened = Open(second, ":last");

        Assert.Equal(("music", id), (reopened.Name, reopened.Id));
        Assert.Equal(["music"], second.Catalog.GetSessionNames());
    }

    [Fact]
    public void Last_WithoutLastSession_IsDefault()
    {
        using var runtime = CreateRuntime();

        Assert.Equal("default", Open(runtime, ":last").Name);
    }

    [Fact]
    public void AppId_IsCreatedOnce_AndKept()
    {
        Guid appId;
        using (var first = CreateRuntime())
            appId = first.Preferences.AppId;
        using var second = CreateRuntime();

        Assert.Equal(appId, second.Preferences.AppId);
    }

    [Fact]
    public void StartSelector_CommandLineWins_ThenTheAppPreference()
    {
        using (var runtime = CreateRuntime())
            runtime.Preferences.App.Set(RuntimePreferences.StartSessionKey, "work");
        using var withPreference = CreateRuntime();
        using var withCommandLine = CreateRuntime(PreferenceLaunchOptions.None with { Session = UserSessionSelector.Named("music") });

        Assert.Equal("work", withPreference.Catalog.GetStartSelector().ToString());
        Assert.Equal("music", withCommandLine.Catalog.GetStartSelector().ToString());
    }

    [Fact]
    public void SameSessionTwiceInOneRuntime_IsRefused()
    {
        using var runtime = CreateRuntime();
        Open(runtime, "default");

        Assert.False(runtime.Catalog.TryOpen(UserSessionSelector.Named("default"), out _, out var error));
        Assert.Contains("already open", error);
    }

    [Fact]
    public void TryGetOpen_FindsOpenSessionsByNameAndLast_NeverNewTemporaryOnes()
    {
        using var runtime = CreateRuntime();
        var music = Open(runtime, "music");
        Open(runtime, ":temp");

        Assert.True(runtime.Catalog.TryGetOpen(UserSessionSelector.Named("music"), out var named));
        Assert.True(runtime.Catalog.TryGetOpen(UserSessionSelector.Last, out var last));
        Assert.Same(music, named);
        Assert.Same(music, last);
        Assert.False(runtime.Catalog.TryGetOpen(UserSessionSelector.Named("work"), out _));
        Assert.False(runtime.Catalog.TryGetOpen(UserSessionSelector.Temporary, out _));

        music.Dispose();
        Assert.False(runtime.Catalog.TryGetOpen(UserSessionSelector.Named("music"), out _));
    }

    [Fact]
    public void ClientKind_IsLockedPerSession_OtherKindsAndReadOnlyRuntimesMayRun()
    {
        using var first = CreateRuntime();
        using var second = CreateRuntime();
        using var readOnly = CreateRuntime(PreferenceLaunchOptions.None with { IsReadOnly = true });
        Assert.True(Open(first, "default").TryOpenClient("avlgui", out var gui, out _));

        var secondSession = Open(second, "default");
        Assert.False(secondSession.TryOpenClient("avlgui", out _, out var error));
        Assert.Contains("another process", error);
        Assert.True(secondSession.TryOpenClient("cli", out _, out _));
        Assert.True(Open(readOnly, "default").TryOpenClient("avlgui", out _, out _));

        gui.Dispose();
        Assert.True(secondSession.TryOpenClient("avlgui", out _, out _));
    }

    [Fact]
    public void ClientPreferences_LiveInTheClientFolderOfTheSession()
    {
        using var runtime = CreateRuntime();
        var session = Open(runtime, "default");
        Assert.True(session.TryOpenClient("avlgui", out var client, out _));

        session.Preferences.Client("avlgui").Set(PreferenceKey<bool>.ForClient("avlgui", "browser.showHidden", false), true);

        Assert.Same(client.Preferences, session.Preferences.Client("avlgui"));
        Assert.True(File.Exists(Path.Combine(_user.SessionsFolderPath, "default", "clients", "avlgui", "default.json")));
        Assert.Throws<InvalidOperationException>(() => session.Preferences.Client("cli"));
    }

    [Fact]
    public void TemporarySession_HasALock_NeverBecomesLast_AndIsCleanedUpOnceStale()
    {
        using var runtime = CreateRuntime();
        var temporary = Open(runtime, ":temp");
        var folderPath = temporary.FolderPath!;

        Assert.True(temporary.IsTemporary);
        Assert.StartsWith(".temp.", temporary.Name);
        Assert.True(File.Exists(folderPath + ".lock"));
        Assert.Null(runtime.Preferences.App.Get(RuntimePreferences.LastSessionKey));
        Assert.Empty(runtime.Catalog.GetSessionNames());

        // Held by this runtime, so another runtime keeps it
        using (var other = CreateRuntime())
            Assert.Equal(0, other.Catalog.CleanUpTemporarySessions());
        Assert.True(Directory.Exists(folderPath));

        temporary.Dispose();
        using var later = CreateRuntime();
        Assert.Equal(1, later.Catalog.CleanUpTemporarySessions());
        Assert.False(Directory.Exists(folderPath));
        Assert.False(File.Exists(folderPath + ".lock"));
    }

    [Fact]
    public void Cleanup_DeletesLeftoversOfCrashes_AndLeavesEarlierTemporarySessions()
    {
        var sessions = _user.SessionsFolderPath;
        Directory.CreateDirectory(Path.Combine(sessions, ".temp.folderonly"));
        Directory.CreateDirectory(sessions);
        File.WriteAllText(Path.Combine(sessions, ".temp.lockonly.lock"), "");
        Directory.CreateDirectory(Path.Combine(sessions, "~temp-earlier"));
        using var runtime = CreateRuntime();

        Assert.Equal(1, runtime.Catalog.CleanUpTemporarySessions());

        Assert.False(Directory.Exists(Path.Combine(sessions, ".temp.folderonly")));
        Assert.False(File.Exists(Path.Combine(sessions, ".temp.lockonly.lock")));
        Assert.True(Directory.Exists(Path.Combine(sessions, "~temp-earlier")));
        Assert.Empty(runtime.Catalog.GetSessionNames());
    }

    [Fact]
    public void TemporaryCopy_TakesThePreferencesOfTheSession_WithAFreshId()
    {
        var themeKey = new PreferenceKey<string>(PreferenceLayer.Session, "view.mode", "details");
        var hiddenKey = PreferenceKey<bool>.ForClient("avlgui", "browser.showHidden", false);
        Guid sourceId;
        using (var runtime = CreateRuntime())
        {
            var music = Open(runtime, "music");
            sourceId = music.Id;
            music.Preferences.Session.Set(themeKey, "icons");
            Assert.True(music.TryOpenClient("avlgui", out var client, out _));
            client.Preferences.Set(hiddenKey, true);
        }

        using var copying = CreateRuntime();
        var copy = Open(copying, ":temp:music");
        Assert.True(copy.TryOpenClient("avlgui", out var copiedClient, out _));

        Assert.NotEqual(sourceId, copy.Id);
        Assert.Equal("icons", copy.Preferences.Session.Get(themeKey));
        Assert.True(copiedClient.Preferences.Get(hiddenKey));
    }

    [Fact]
    public void ReadOnlyRuntime_WritesNothing_AndKeepsTemporarySessionsInMemory()
    {
        using var runtime = CreateRuntime(PreferenceLaunchOptions.None with { IsReadOnly = true });

        var named = Open(runtime, "music");
        named.Preferences.Session.Set(new PreferenceKey<int>(PreferenceLayer.Session, "count", 0), 3);
        var temporary = Open(runtime, ":temp");

        Assert.Null(temporary.FolderPath);
        Assert.False(Directory.Exists(_user.FolderPath));
    }

    [Fact]
    public void Overrides_ReachTheSessionAndClientStores()
    {
        var overrides = PreferenceLaunchOptions.Parse(["--Preferences:Session:view.mode=icons", "--Preferences:Client:avlgui:browser.showHidden=true"], out _).Overrides;
        using var runtime = CreateRuntime(PreferenceLaunchOptions.None with { Overrides = overrides });
        var session = Open(runtime, "default");
        Assert.True(session.TryOpenClient("avlgui", out var client, out _));

        Assert.Equal("icons", session.Preferences.Session.Get(new PreferenceKey<string>(PreferenceLayer.Session, "view.mode", "details")));
        Assert.True(client.Preferences.Get(PreferenceKey<bool>.ForClient("avlgui", "browser.showHidden", false)));
        runtime.Catalog.LogUnclaimedOverrides();
    }

    public void Dispose()
    {
        if (Directory.Exists(_user.FolderPath))
            Directory.Delete(_user.FolderPath, recursive: true);
    }

    private Runtime CreateRuntime(PreferenceLaunchOptions? options = null)
    {
        options ??= PreferenceLaunchOptions.None;
        var fileSystem = new FileSystem();
        var vfs = new VirtualFileSystem(fileSystem, NullLogger<VirtualFileSystem>.Instance);
        var preferences = new RuntimePreferences(_user, RuntimeSession.Create(options.IsReadOnly), options, fileSystem, vfs, PlainJsonPreferenceCodec.Instance,
            NullLogger<PreferenceStore>.Instance, NullLogger<RuntimePreferences>.Instance);
        var catalog = new UserSessionCatalog(preferences, options, fileSystem, vfs, PlainJsonPreferenceCodec.Instance, NullLoggerFactory.Instance);
        return new Runtime(preferences, catalog, vfs);
    }

    private static UserSession Open(Runtime runtime, string selector)
    {
        Assert.True(UserSessionSelector.TryParse(selector, out var parsed, out var parseError), parseError);
        Assert.True(runtime.Catalog.TryOpen(parsed, out var session, out var error), error);
        return session;
    }

    private sealed record Runtime(RuntimePreferences Preferences, UserSessionCatalog Catalog, VirtualFileSystem Vfs) : IDisposable
    {
        public void Dispose()
        {
            Catalog.Dispose();
            Preferences.Dispose();
            Vfs.Dispose();
        }
    }

    private readonly CelliniUser _user = new(Path.Combine(Path.GetTempPath(), "cellini-tests-profile-" + Guid.NewGuid().ToString("N")));
}
