namespace Cellini.UI.Windowing;

/// <summary>
/// Command line options of GUI clients about their windows, see docs/CommandLine.md. The session is picked by Core, see <see cref="Core.Preferences.PreferenceLaunchOptions"/>.
/// </summary>
/// <param name="Windows">One entry per <c>--window</c>, in the given order. Replaces the session's stored windows. Empty to restore them.</param>
/// <param name="IgnoresWindowPlacement">
/// <c>--ignore-window-placement</c>: restores the session's windows at the default placement, cascaded, instead of their stored ones, eg. to repair a window placed off screen.
/// The stored placements are replaced once the windows are moved or resized.
/// </param>
public sealed record LaunchOptions(IReadOnlyList<WindowLaunchSpec> Windows, bool IgnoresWindowPlacement)
{
    public const string Usage =
        $"""
        --window {WindowLaunchSpec.Syntax}
                                Opens a window at this size and position instead of the session's windows. Eg. --window 1200x800+100+50
        --ignore-window-placement
                                Opens the session's windows at the default size and position instead of their stored ones.
        """;

    /// <summary>
    /// Reads the options from <paramref name="args"/>. Arguments it does not know are skipped, as the UI framework may take its own.
    /// </summary>
    /// <param name="errors">One message per invalid option; the option is skipped</param>
    public static LaunchOptions Parse(IReadOnlyList<string> args, out List<string> errors)
    {
        errors = [];
        var windows = new List<WindowLaunchSpec>();
        var ignoresWindowPlacement = false;
        for (var index = 0; index < args.Count; index++)
        {
            switch (args[index])
            {
                case "--ignore-window-placement":
                    ignoresWindowPlacement = true;
                    break;
                case "--window" when index + 1 < args.Count:
                    var text = args[++index];
                    if (WindowLaunchSpec.TryParse(text, out var spec, out var error))
                        windows.Add(spec);
                    else
                        errors.Add(error);
                    break;
                case "--window":
                    errors.Add($"--window needs a value: {WindowLaunchSpec.Syntax}");
                    break;
            }
        }
        return new LaunchOptions(windows, ignoresWindowPlacement);
    }
}
