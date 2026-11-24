namespace Cellini.GUILib.Windowing;

/// <summary>
/// A screen as reported by the client's UI framework
/// </summary>
/// <param name="Name">Display name, eg. the monitor model. May be <c>null</c> or shared by identical monitors.</param>
/// <param name="WorkingArea">The bounds without task bars and docks</param>
/// <param name="Scaling">Physical pixels per logical pixel, eg. 1.5 at 150%</param>
public sealed record ScreenInfo(string? Name, ScreenArea Bounds, ScreenArea WorkingArea, double Scaling, bool IsPrimary);
