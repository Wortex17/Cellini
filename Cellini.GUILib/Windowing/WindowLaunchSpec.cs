using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Cellini.GUILib.Windowing;

/// <summary>
/// How to open one window, as given on the command line with <c>--window</c>. Overrides the stored placement.
/// </summary>
/// <remarks>
/// <para>
/// Syntax: an optional geometry, followed by <c>;key=value</c> attributes, all optional:
/// <c>[WIDTHxHEIGHT][+X+Y][;screen=SCREEN][;state=normal|maximized]</c>.
/// Eg. <c>1200x800+100+50</c>, <c>1200x800;screen=2</c>, <c>+0+0;screen=2;state=maximized</c>.
/// </para>
/// <para>
/// Sizes and positions are physical pixels. Negative positions need their sign after the plus, eg. <c>+-1920+0</c>.
/// With a screen, the position is relative to that screen's top left corner, otherwise to the desktop's.
/// Without a position, the window is centered on its screen. <c>SCREEN</c> is a 1-based index or a display name.
/// </para>
/// <para>
/// Each <c>--window</c> stands for one window, so more attributes (eg. a location to open) can be added per window later.
/// </para>
/// </remarks>
public sealed partial record WindowLaunchSpec(int? Width, int? Height, int? X, int? Y, string? Screen, bool? IsMaximized)
{
    public const string Syntax = "[WIDTHxHEIGHT][+X+Y][;screen=SCREEN][;state=normal|maximized]";

    public static bool TryParse(string text, [NotNullWhen(true)] out WindowLaunchSpec? spec, [NotNullWhen(false)] out string? error)
    {
        spec = null;
        var parts = text.Split(';', StringSplitOptions.TrimEntries);
        int? width = null, height = null, x = null, y = null;
        string? screen = null;
        bool? isMaximized = null;

        for (var index = 0; index < parts.Length; index++)
        {
            var part = parts[index];
            if (part.Length == 0)
                continue;

            var separatorIndex = part.IndexOf('=');
            if (separatorIndex < 0)
            {
                // Only the first part may be a geometry, so attributes stay unambiguous
                var match = GeometryPattern().Match(part);
                if (index != 0 || !match.Success)
                {
                    error = $"Invalid window geometry '{part}'. Use eg. 1200x800+100+50; syntax: {Syntax}";
                    return false;
                }
                if (match.Groups["width"].Success)
                {
                    width = ParseNumber(match.Groups["width"].Value);
                    height = ParseNumber(match.Groups["height"].Value);
                }
                if (match.Groups["x"].Success)
                {
                    x = ParseNumber(match.Groups["x"].Value);
                    y = ParseNumber(match.Groups["y"].Value);
                }
                continue;
            }

            var key = part[..separatorIndex].Trim();
            var value = part[(separatorIndex + 1)..].Trim();
            switch (key)
            {
                case "screen" when value.Length > 0:
                    screen = value;
                    break;
                case "state" when value is "normal" or "maximized":
                    isMaximized = value == "maximized";
                    break;
                default:
                    error = $"Invalid window attribute '{part}'. Known: screen=SCREEN, state=normal|maximized; syntax: {Syntax}";
                    return false;
            }
        }

        if (width is <= 0 || height is <= 0)
        {
            error = $"Invalid window size in '{text}'. Width and height must be positive.";
            return false;
        }

        spec = new WindowLaunchSpec(width, height, x, y, screen, isMaximized);
        error = null;
        return true;
    }

    private static int ParseNumber(string text) => int.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^(?:(?<width>\d+)x(?<height>\d+))?(?:\+(?<x>-?\d+)\+(?<y>-?\d+))?$")]
    private static partial Regex GeometryPattern();
}
