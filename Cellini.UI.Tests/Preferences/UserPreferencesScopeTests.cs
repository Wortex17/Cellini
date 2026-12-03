using Cellini.UI.Preferences;

namespace Cellini.UI.Tests.Preferences;

public class UserPreferencesScopeTests
{
    [Fact]
    public void Scope_PrefixesKeysAndListsOnlyItsOwn()
    {
        var preferences = new UserPreferences();
        preferences.SetValue("other", 1);
        using var scope = UserPreferencesContext.Default.CreateScope(preferences, "grid");

        scope.SetValue("columns.name.width", 120.0);

        Assert.True(preferences.TryGetValue<double>("context.default.grid.columns.name.width", out var width));
        Assert.Equal(120.0, width);
        Assert.Equal(["columns.name.width"], scope.GetKeys());
    }

    [Fact]
    public void Clear_RemovesOnlyTheScopesKeys()
    {
        var preferences = new UserPreferences();
        preferences.SetValue("other", 1);
        using var scope = new UserPreferencesScope(preferences, "grid.");
        scope.SetValue("a", 1);
        scope.SetValue("b", 2);

        scope.Clear();

        Assert.Equal(["other"], preferences.GetKeys());
    }

    [Fact]
    public void Changed_ForwardsOwnKeysAndClearingTheParent()
    {
        var preferences = new UserPreferences();
        using var scope = new UserPreferencesScope(preferences, "grid.");
        var changedKeys = new List<string?>();
        scope.Changed += (_, e) => changedKeys.Add(e.Key);

        preferences.SetValue("other", 1);
        preferences.SetValue("grid.a", 1);
        preferences.Clear();

        // The store reports clearing per removed key
        Assert.Equal(["a", "a"], changedKeys);
    }
}
