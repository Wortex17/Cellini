namespace Cellini.GUILib.Windowing;

/// <summary>
/// Command line options of GUI clients about their windows
/// </summary>
/// <param name="Windows">One entry per <c>--window</c>, in the given order. Empty to use the stored placement.</param>
/// <param name="IgnoresLastWindow">
/// <c>--ignore-last-window</c>: opens windows at the default placement instead of the last stored one, eg. to repair a window placed off screen.
/// The stored placement is replaced once the window is moved or resized.
/// </param>
public sealed record LaunchOptions(IReadOnlyList<WindowLaunchSpec> Windows, bool IgnoresLastWindow)
{
    public const string Usage =
        $"""
        --window {WindowLaunchSpec.Syntax}
                                Opens the window at this size and position instead of the last one. Eg. --window 1200x800+100+50
        --ignore-last-window    Opens the window at the default size and position instead of the last one.
        """;

    /// <summary>
    /// Reads the options from <paramref name="args"/>. Arguments it does not know are skipped, as the UI framework may take its own.
    /// </summary>
    /// <param name="errors">One message per invalid option; the option is skipped</param>
    public static LaunchOptions Parse(IReadOnlyList<string> args, out List<string> errors)
    {
        errors = [];
        var windows = new List<WindowLaunchSpec>();
        var ignoresLastWindow = false;
        for (var index = 0; index < args.Count; index++)
        {
            switch (args[index])
            {
                case "--ignore-last-window":
                    ignoresLastWindow = true;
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
        return new LaunchOptions(windows, ignoresLastWindow);
    }
}
