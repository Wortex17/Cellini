using System.Diagnostics.CodeAnalysis;
using Cellini.GUILib.Preferences;

namespace Cellini.GUILib.Windowing;

/// <summary>
/// Keeps window placements in the user preferences.
/// </summary>
/// <remarks>
/// For now there is a single "last" placement: whichever window was moved or resized last stores it, and new windows open there.
/// Placements per window or per layout may follow.
/// </remarks>
public sealed class WindowPlacementStore(IUserPreferences preferences)
{
    public const string LastPlacementKey = "windows.last";

    public bool TryGetLast([NotNullWhen(true)] out WindowPlacement? placement)
    {
        if (preferences.TryGetValue(LastPlacementKey, out placement) && placement.Bounds.Width > 0 && placement.Bounds.Height > 0)
            return true;
        placement = null;
        return false;
    }

    public void SetLast(WindowPlacement placement) => preferences.SetValue(LastPlacementKey, placement);
}
