using System.Text.Json.Nodes;
using Cellini.UI.Appearance;
using Cellini.UI.Preferences;
using Cellini.UI.Threading;

namespace Cellini.UI.Tests.Preferences;

// Storing, merging and following files is up to the store of Core, see its tests
public sealed class UserPreferencesTests
{
    [Fact]
    public void SetValue_IsKeptInTheStore_EnumsByName()
    {
        var preferences = new UserPreferences();
        preferences.SetValue("a.number", 42.5);
        preferences.SetValue("a.theme", ThemeMode.Dark);

        Assert.True(preferences.TryGetValue<double>("a.number", out var number));
        Assert.Equal(42.5, number);
        Assert.True(preferences.TryGetValue<ThemeMode>("a.theme", out var themeMode));
        Assert.Equal(ThemeMode.Dark, themeMode);
        Assert.Equal("Dark", preferences.Store.GetRaw("a.theme")!.GetValue<string>());
        Assert.Equal(["a.number", "a.theme"], preferences.GetKeys().Order());
    }

    [Fact]
    public void TryGetValue_FailsForMissingKeyAndOtherType()
    {
        var preferences = new UserPreferences();
        preferences.SetValue("text", "not a number");

        Assert.False(preferences.TryGetValue<int>("missing", out _));
        Assert.False(preferences.TryGetValue<int>("text", out _));
        Assert.True(preferences.TryGetValue<JsonNode>("text", out _));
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
        Assert.True(preferences.RemoveValue("a"));
        Assert.False(preferences.RemoveValue("a"));
        preferences.SetValue("b", 1);
        preferences.Clear();

        Assert.Equal(["a", "a", "a", "b", "b"], changedKeys);
    }

    [Fact]
    public void Changed_IsPostedToTheUIThread_WhenRaisedElsewhere()
    {
        var dispatcher = new QueueingDispatcher();
        var store = new UserPreferences().Store;
        using var preferences = new UserPreferences(store, dispatcher);
        var changedKeys = new List<string?>();
        preferences.Changed += (_, e) => changedKeys.Add(e.Key);

        dispatcher.HasAccess = true;
        preferences.SetValue("a", 1);
        dispatcher.HasAccess = false;
        preferences.SetValue("b", 1);

        Assert.Equal(["a"], changedKeys);
        dispatcher.RunQueued();
        Assert.Equal(["a", "b"], changedKeys);
    }

    private sealed class QueueingDispatcher : IUIDispatcher
    {
        public bool HasAccess { get; set; }

        public bool CheckAccess() => HasAccess;

        public void Post(Action action) => _queue.Enqueue(action);

        public void RunQueued()
        {
            while (_queue.TryDequeue(out var action))
                action();
        }

        private readonly Queue<Action> _queue = [];
    }
}
