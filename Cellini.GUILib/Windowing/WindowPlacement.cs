namespace Cellini.GUILib.Windowing;

/// <summary>
/// Where a window is and how large, as stored in the user preferences
/// </summary>
/// <param name="Bounds">
/// Position of the window and size of its content, in physical pixels.
/// For a maximized window, the bounds it returns to when restored.
/// </param>
/// <param name="ScreenName">Name of the screen the window was on, to find it again, see <see cref="ScreenInfo.Name"/></param>
/// <param name="ScreenBounds">Bounds of that screen, to tell identical monitors apart</param>
public sealed record WindowPlacement(ScreenArea Bounds, bool IsMaximized, string? ScreenName, ScreenArea? ScreenBounds);
