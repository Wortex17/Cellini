using System.Diagnostics.CodeAnalysis;
using Cellini.GUILib.Preferences;

namespace Cellini.GUILib.Windowing;

/// <summary>
/// Keeps the placement of one window in its window preferences, and the last placement of any window in the session preferences.
/// </summary>
/// <remarks>
/// The last placement is where new windows of the session open that have nothing else to go by, see docs/SessionsDesign.md.
/// </remarks>
/// <param name="windowPreferences">Preferences of the window</param>
/// <param name="sessionPreferences">Preferences of the window's session</param>
public sealed class WindowPlacementStore(IUserPreferences windowPreferences, IUserPreferences sessionPreferences)
{
    /// <summary>
    /// Key of the window's own placement, in the window preferences
    /// </summary>
    public const string PlacementKey = "window.placement";

    /// <summary>
    /// Key of the placement of the window moved or resized last, in the session preferences
    /// </summary>
    public const string LastPlacementKey = "windows.last";

    public bool TryGetWindowPlacement([NotNullWhen(true)] out WindowPlacement? placement) => TryGet(windowPreferences, PlacementKey, out placement);

    public bool TryGetLastPlacement([NotNullWhen(true)] out WindowPlacement? placement) => TryGet(sessionPreferences, LastPlacementKey, out placement);

    /// <summary>
    /// Stores <paramref name="placement"/> as the window's placement and as the session's last one
    /// </summary>
    public void Save(WindowPlacement placement)
    {
        windowPreferences.SetValue(PlacementKey, placement);
        sessionPreferences.SetValue(LastPlacementKey, placement);
    }

    private static bool TryGet(IUserPreferences preferences, string key, [NotNullWhen(true)] out WindowPlacement? placement)
    {
        if (preferences.TryGetValue<WindowPlacement>(key, out var stored) && stored.Bounds.Width > 0 && stored.Bounds.Height > 0)
        {
            placement = stored;
            return true;
        }
        placement = null;
        return false;
    }
}
