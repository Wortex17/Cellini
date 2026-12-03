using System.Text;
using System.Text.Json.Nodes;
using Cellini.Core.Preferences;
using Cellini.Core.Tests.VFS;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.Preferences;

// Two stores on one file stand for two runtimes. Watchers are fired by hand.
public sealed class PreferenceStoreTests : IDisposable
{
    public PreferenceStoreTests()
    {
        _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("prefs"));
        _vfs = new VirtualFileSystem(_fileSystem, NullLogger<VirtualFileSystem>.Instance);
    }

    [Fact]
    public void Get_WithoutValue_GivesTheDefault()
    {
        using var store = Open();

        Assert.Equal("light", store.Get(Theme));
        Assert.Equal([], store.GetPaths());
    }

    [Fact]
    public void Set_PersistsAtOnce_AndAnotherStoreReadsIt()
    {
        using (var store = Open())
            store.Set(Theme, "dark");

        using var reopened = Open();

        Assert.Equal("dark", reopened.Get(Theme));
        Assert.Contains("\"appearance.themeMode\": \"dark\"", ReadFile());
    }

    [Fact]
    public void Save_IsAtomic_AndLeavesNoTemporaryFiles()
    {
        using var store = Open();

        store.Set(Theme, "dark");
        store.Set(Roots, ["D:/Music"]);

        Assert.Equal(["app.json", "app.json.lock"], _fileSystem.Mock.Directory.GetFiles(TestFileSystem.NativePath("prefs")).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void Saves_MergePerPath_SoChangesOfOtherRuntimesStay()
    {
        using var first = Open();
        using var second = Open();
        var externalPaths = new List<string>();
        second.Changed += (_, e) =>
        {
            if (e.IsExternal)
                externalPaths.Add(e.Path);
        };

        first.Set(Theme, "dark");
        second.Set(Roots, ["D:/Music"]);

        using var third = Open();
        Assert.Equal("dark", third.Get(Theme));
        Assert.Equal(["D:/Music"], third.Get(Roots));
        // The second store took over the first one's change when it saved
        Assert.Equal("dark", second.Get(Theme));
        Assert.Equal(["appearance.themeMode"], externalPaths);
    }

    [Fact]
    public void Saves_OfOnePath_LastWriterWins()
    {
        using var first = Open();
        using var second = Open();

        first.Set(Theme, "dark");
        second.Set(Theme, "light");

        using var third = Open();
        Assert.Equal("light", third.Get(Theme));
    }

    [Fact]
    public void FollowingStore_SeesChangesOfOtherRuntimes_ButNotItsOwnWrites()
    {
        using var following = Open(_vfs);
        var events = new List<PreferenceChangedEventArgs>();
        following.Changed += (_, e) => events.Add(e);

        following.Set(Theme, "dark");
        RaiseFileReplaced();
        using (var other = Open())
            other.Set(Roots, ["D:/Music"]);
        RaiseFileReplaced();

        Assert.Equal([("appearance.themeMode", false), ("music.libraryRoots", true)], events.Select(e => (e.Path, e.IsExternal)));
        Assert.Equal(["D:/Music"], following.Get(Roots));
    }

    [Fact]
    public void BrokenFile_IsReadAsEmpty_AndReplacedOnSave()
    {
        _fileSystem.Mock.AddFile(FilePath, new System.IO.Abstractions.TestingHelpers.MockFileData("{ not json"));
        using var store = Open();
        Assert.Equal("light", store.Get(Theme));

        store.Set(Theme, "dark");

        using var reopened = Open();
        Assert.Equal("dark", reopened.Get(Theme));
    }

    [Fact]
    public void StoredValueOfAnotherType_GivesTheDefault()
    {
        using (var store = Open())
            store.SetRaw(Theme.Path, JsonValue.Create(42));

        using var reopened = Open();

        Assert.Equal("light", reopened.Get(Theme));
        Assert.Equal(0, reopened.Get(new PreferenceKey<int>(PreferenceLayer.App, "missing.count", 0)));
    }

    [Fact]
    public void Overrides_WinUntilWritten_AndAreNeverSaved()
    {
        var overrides = new Dictionary<string, string>
        {
            [Theme.Path] = "dark",
            [Roots.Path] = "[\"D:/Music\",\"E:/More\"]",
            [Count.Path] = "not a number",
            ["typo.key"] = "1",
        };
        using var store = Open(overrides: overrides);

        Assert.Equal("dark", store.Get(Theme));
        Assert.Equal(["D:/Music", "E:/More"], store.Get(Roots));
        Assert.Equal(3, store.Get(Count));
        Assert.Equal(["typo.key"], store.GetUnclaimedOverridePaths());
        Assert.False(_fileSystem.Mock.File.Exists(FilePath));

        store.Set(Theme, "light");

        Assert.Equal("light", store.Get(Theme));
        Assert.DoesNotContain("E:/More", ReadFile());
    }

    [Fact]
    public void ReadOnlyStore_ReadsOnce_AndNeverWrites()
    {
        using (var store = Open())
            store.Set(Theme, "dark");
        var before = ReadFile();

        using var readOnly = PreferenceStore.LoadReadOnly(PreferenceLayer.App, null, FilePath, _fileSystem, NullLogger<PreferenceStore>.Instance);
        Assert.Equal("dark", readOnly.Get(Theme));
        readOnly.Set(Theme, "solarized");

        Assert.True(readOnly.IsReadOnly);
        Assert.Equal("solarized", readOnly.Get(Theme));
        Assert.Equal(before, ReadFile());
    }

    [Fact]
    public void InMemoryStore_HasNoFile()
    {
        using var store = PreferenceStore.CreateInMemory(PreferenceLayer.Session, null, NullLogger<PreferenceStore>.Instance);

        store.Set(SessionRoots, ["D:/Music"]);

        Assert.Null(store.FilePath);
        Assert.Equal(["D:/Music"], store.Get(SessionRoots));
    }

    [Fact]
    public void Clear_RemovesEveryValue_AndPersistsIt()
    {
        using var store = Open();
        store.Set(Theme, "dark");
        var cleared = new List<string>();
        store.Changed += (_, e) => cleared.Add(e.Path);

        store.Clear();

        using var reopened = Open();
        Assert.Equal("light", reopened.Get(Theme));
        Assert.Equal(["appearance.themeMode"], cleared);
    }

    [Fact]
    public void RawPaths_ServeKeysOnlyKnownAtRuntime()
    {
        using var store = Open();

        store.SetRaw("columns.name.width", JsonValue.Create(240.5));
        store.SetRaw("columns.size.width", JsonValue.Create(80));
        store.SetRaw("columns.size.width", null);

        Assert.Equal(240.5, store.GetRaw("columns.name.width")!.GetValue<double>());
        Assert.Null(store.GetRaw("columns.size.width"));
        Assert.Equal(["columns.name.width"], store.GetPaths());
    }

    [Fact]
    public void KeysOfAnotherLayerOrClient_AreRejected()
    {
        using var store = Open();
        using var client = PreferenceStore.CreateInMemory(PreferenceLayer.Client, "avlgui", NullLogger<PreferenceStore>.Instance);

        Assert.Throws<ArgumentException>(() => store.Get(SessionRoots));
        Assert.Throws<ArgumentException>(() => client.Get(PreferenceKey<bool>.ForClient("cli", "colors", false)));
        Assert.Throws<ArgumentException>(() => new PreferenceKey<bool>(PreferenceLayer.Client, "x", false));
        Assert.False(client.Get(PreferenceKey<bool>.ForClient("avlgui", "browser.showHidden", false)));
    }

    public void Dispose() => _vfs.Dispose();

    private PreferenceStore Open(IVirtualFileSystem? vfs = null, IReadOnlyDictionary<string, string>? overrides = null)
    {
        return PreferenceStore.Open(PreferenceLayer.App, null, FilePath, _fileSystem, vfs, NullLogger<PreferenceStore>.Instance, overrides: overrides);
    }

    // Like an atomic save of another runtime, which the watcher of the folder reports as a rename onto the file
    private void RaiseFileReplaced() => _fileSystem.GetLiveWatcher(TestFileSystem.NativePath("prefs")).RaiseRenamed("app.json.0123.tmp", "app.json");

    private string ReadFile() => Encoding.UTF8.GetString(_fileSystem.Mock.File.ReadAllBytes(FilePath));

    private static readonly string FilePath = TestFileSystem.NativePath("prefs/app.json");
    private static readonly PreferenceKey<string> Theme = new(PreferenceLayer.App, "appearance.themeMode", "light");
    private static readonly PreferenceKey<List<string>> Roots = new(PreferenceLayer.App, "music.libraryRoots", []);
    private static readonly PreferenceKey<List<string>> SessionRoots = new(PreferenceLayer.Session, "music.libraryRoots", []);
    private static readonly PreferenceKey<int> Count = new(PreferenceLayer.App, "views.count", 3);

    private readonly TestFileSystem _fileSystem = new();
    private readonly VirtualFileSystem _vfs;
}
