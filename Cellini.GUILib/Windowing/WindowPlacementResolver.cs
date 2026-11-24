namespace Cellini.GUILib.Windowing;

/// <summary>
/// Decides where a window opens, from a command line spec or a stored placement, and keeps it reachable on the current screens.
/// </summary>
public static class WindowPlacementResolver
{
    /// <summary>
    /// Least part of a window's top edge, where its title bar is, that must be on a screen; otherwise the window is moved onto one
    /// </summary>
    public const double MinVisibleTopEdgeFraction = 0.5;

    /// <summary>
    /// Height of the top edge checked by <see cref="MinVisibleTopEdgeFraction"/>, in physical pixels
    /// </summary>
    public const int TopEdgeHeight = 32;

    /// <summary>
    /// The placement for a window opened with <paramref name="spec"/>; what the spec leaves open comes from the defaults
    /// </summary>
    /// <param name="defaultLogicalSize">Content size in logical pixels if the spec gives none, scaled by the screen</param>
    public static WindowPlacement FromSpec(WindowLaunchSpec spec, IReadOnlyList<ScreenInfo> screens, (double Width, double Height) defaultLogicalSize)
    {
        var screen = FindSpecScreen(spec, screens);
        var scaling = screen?.Scaling ?? 1;
        var width = spec.Width ?? (int)Math.Round(defaultLogicalSize.Width * scaling);
        var height = spec.Height ?? (int)Math.Round(defaultLogicalSize.Height * scaling);

        int x, y;
        if (spec.X is { } specX && spec.Y is { } specY)
        {
            // Relative to the chosen screen, absolute otherwise
            x = specX + (spec.Screen is not null && screen is not null ? screen.Bounds.X : 0);
            y = specY + (spec.Screen is not null && screen is not null ? screen.Bounds.Y : 0);
        }
        else
        {
            var area = screen?.WorkingArea ?? new ScreenArea(0, 0, width, height);
            x = area.X + (area.Width - width) / 2;
            y = area.Y + (area.Height - height) / 2;
        }

        var placement = new WindowPlacement(new ScreenArea(x, y, width, height), spec.IsMaximized ?? false, screen?.Name, screen?.Bounds);
        return FitToScreens(placement, screens);
    }

    /// <summary>
    /// Moves <paramref name="placement"/> onto a screen if its title bar would be off all screens, eg. after a monitor was removed.
    /// Shrinks it to that screen's working area if it is larger.
    /// </summary>
    /// <remarks>
    /// Moves it onto the screen it was stored for if that is still there, otherwise onto the primary screen.
    /// A window that is reachable stays as it is, even if it spans several screens.
    /// </remarks>
    public static WindowPlacement FitToScreens(WindowPlacement placement, IReadOnlyList<ScreenInfo> screens)
    {
        if (screens.Count == 0 || IsReachable(placement.Bounds, screens))
            return placement;

        var screen = FindStoredScreen(placement, screens) ?? screens.FirstOrDefault(candidate => candidate.IsPrimary) ?? screens[0];
        var area = screen.WorkingArea;
        var bounds = placement.Bounds;
        var width = Math.Min(bounds.Width, area.Width);
        var height = Math.Min(bounds.Height, area.Height);
        var x = Math.Clamp(bounds.X, area.X, area.Right - width);
        var y = Math.Clamp(bounds.Y, area.Y, area.Bottom - height);
        return placement with { Bounds = new ScreenArea(x, y, width, height), ScreenName = screen.Name, ScreenBounds = screen.Bounds };
    }

    /// <summary>
    /// Offset between cascaded windows, in logical pixels, see <see cref="Cascade"/>
    /// </summary>
    public const int CascadeOffset = 32;

    /// <summary>
    /// The placement of a window with nothing to go by: <paramref name="defaultLogicalSize"/>, centered on the primary screen
    /// </summary>
    public static WindowPlacement Default(IReadOnlyList<ScreenInfo> screens, (double Width, double Height) defaultLogicalSize)
        => FromSpec(new WindowLaunchSpec(null, null, null, null, null, null), screens, defaultLogicalSize);

    /// <summary>
    /// Moves <paramref name="placement"/> right and down by <paramref name="steps"/> times <see cref="CascadeOffset"/>, like Windows cascades new windows,
    /// so windows opened from the same placement do not hide each other.
    /// </summary>
    /// <remarks>Stays within the working area of its screen as far as the window fits, and on the current screens.</remarks>
    public static WindowPlacement Cascade(WindowPlacement placement, int steps, IReadOnlyList<ScreenInfo> screens)
    {
        var screen = FindScreenOf(placement.Bounds, screens);
        var offset = (int)Math.Round(CascadeOffset * (screen?.Scaling ?? 1)) * steps;
        var bounds = placement.Bounds;
        var x = bounds.X + offset;
        var y = bounds.Y + offset;
        if (screen is not null)
        {
            var area = screen.WorkingArea;
            x = Math.Max(area.X, Math.Min(x, area.Right - bounds.Width));
            y = Math.Max(area.Y, Math.Min(y, area.Bottom - bounds.Height));
        }
        return FitToScreens(placement with { Bounds = bounds with { X = x, Y = y } }, screens);
    }

    /// <returns>The screen <paramref name="bounds"/> lies on mostly, by its center; <c>null</c> if none</returns>
    public static ScreenInfo? FindScreenOf(ScreenArea bounds, IReadOnlyList<ScreenInfo> screens)
        => screens.FirstOrDefault(screen => screen.Bounds.Contains(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2))
           ?? screens.MaxBy(screen => Area(screen.Bounds.Intersect(bounds)));

    /// <returns>Whether enough of the window's top edge is on the screens' working areas to grab and move it</returns>
    private static bool IsReachable(ScreenArea bounds, IReadOnlyList<ScreenInfo> screens)
    {
        var topEdge = bounds with { Height = Math.Min(TopEdgeHeight, bounds.Height) };
        // Screens do not overlap, so the visible parts add up
        var visibleWidth = screens.Sum(screen => topEdge.Intersect(screen.WorkingArea).Width);
        return visibleWidth >= topEdge.Width * MinVisibleTopEdgeFraction;
    }

    private static ScreenInfo? FindStoredScreen(WindowPlacement placement, IReadOnlyList<ScreenInfo> screens)
        => screens.FirstOrDefault(screen => screen.Name == placement.ScreenName && screen.Bounds == placement.ScreenBounds)
           ?? screens.FirstOrDefault(screen => placement.ScreenName is not null && screen.Name == placement.ScreenName);

    private static ScreenInfo? FindSpecScreen(WindowLaunchSpec spec, IReadOnlyList<ScreenInfo> screens)
    {
        if (spec.Screen is { } screenText)
        {
            if (int.TryParse(screenText, out var number) && number >= 1 && number <= screens.Count)
                return screens[number - 1];
            if (screens.FirstOrDefault(screen => string.Equals(screen.Name, screenText, StringComparison.OrdinalIgnoreCase)) is { } namedScreen)
                return namedScreen;
        }
        if (spec.X is { } x && spec.Y is { } y && screens.FirstOrDefault(screen => screen.Bounds.Contains(x, y)) is { } screenAtPosition)
            return screenAtPosition;
        return screens.FirstOrDefault(screen => screen.IsPrimary) ?? screens.FirstOrDefault();
    }

    private static long Area(ScreenArea area) => (long)area.Width * area.Height;
}
