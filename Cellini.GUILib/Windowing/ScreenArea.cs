using System.Text.Json.Serialization;

namespace Cellini.GUILib.Windowing;

/// <summary>
/// A rectangle on the desktop in physical pixels, eg. a screen or a window. The desktop spans all screens; secondary screens may have negative coordinates.
/// </summary>
public readonly record struct ScreenArea(int X, int Y, int Width, int Height)
{
    // Derived, so not stored with placements
    [JsonIgnore]
    public int Right => X + Width;

    [JsonIgnore]
    public int Bottom => Y + Height;

    /// <returns>The overlap of both areas, empty (zero size) if they do not overlap</returns>
    public ScreenArea Intersect(ScreenArea other)
    {
        var left = Math.Max(X, other.X);
        var top = Math.Max(Y, other.Y);
        var right = Math.Min(Right, other.Right);
        var bottom = Math.Min(Bottom, other.Bottom);
        return right <= left || bottom <= top ? default : new ScreenArea(left, top, right - left, bottom - top);
    }

    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
}
