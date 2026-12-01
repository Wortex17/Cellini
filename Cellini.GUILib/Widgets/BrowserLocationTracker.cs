using System.Diagnostics.CodeAnalysis;
using Cellini.Core.NodeGraphR2;
using Cellini.GUILib.Preferences;

namespace Cellini.GUILib.Widgets;

/// <summary>
/// Stores the location of a <see cref="INodeGraphBrowser"/> in preferences whenever it changes, so a restored window opens there again.
/// </summary>
/// <remarks>Usually given the window preferences. Dispose to stop tracking.</remarks>
public sealed class BrowserLocationTracker : IDisposable
{
    public const string LocationKey = "browser.location";

    public BrowserLocationTracker(INodeGraphBrowser browser, IUserPreferences preferences)
    {
        _browser = browser;
        _preferences = preferences;
        browser.LocationChanged += HandleLocationChanged;
    }

    public void Dispose()
    {
        _browser.LocationChanged -= HandleLocationChanged;
    }

    /// <returns><c>false</c> if no location is stored, or it is no valid <c>node://</c> path, eg. one in the old <c>vfs://</c> form</returns>
    public static bool TryGetStoredLocation(IUserPreferences preferences, [NotNullWhen(true)] out NodePath? location)
    {
        location = null;
        return preferences.TryGetValue<string>(LocationKey, out var text) && NodePath.TryParse(text, out location) && location.Scheme == NodePath.NodeScheme;
    }

    private void HandleLocationChanged(object? sender, EventArgs e)
    {
        if (_browser.LocationPath is { } location)
            _preferences.SetValue(LocationKey, location.ToString());
    }

    private readonly INodeGraphBrowser _browser;
    private readonly IUserPreferences _preferences;
}
