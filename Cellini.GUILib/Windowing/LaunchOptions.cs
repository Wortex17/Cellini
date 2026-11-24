using Cellini.GUILib.Sessions;

namespace Cellini.GUILib.Windowing;

/// <summary>
/// Command line options of GUI clients about their session and windows, see docs/CommandLine.md
/// </summary>
/// <param name="Session"><c>--session</c>: the session to open; <c>null</c> to use <see cref="SessionSettings.StartWith"/></param>
/// <param name="Windows">One entry per <c>--window</c>, in the given order. Replaces the session's stored windows. Empty to restore them.</param>
/// <param name="IgnoresWindowPlacement">
/// <c>--ignore-window-placement</c>: restores the session's windows at the default placement, cascaded, instead of their stored ones, eg. to repair a window placed off screen.
/// The stored placements are replaced once the windows are moved or resized.
/// </param>
public sealed record LaunchOptions(SessionSelector? Session, IReadOnlyList<WindowLaunchSpec> Windows, bool IgnoresWindowPlacement)
{
    public const string Usage =
        $"""
        --session NAME|{SessionSelector.LastText}|{SessionSelector.TemporaryText}
                                Opens this session, {SessionSelector.LastText} for the one used last, {SessionSelector.TemporaryText} for a new temporary one.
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
        SessionSelector? session = null;
        var windows = new List<WindowLaunchSpec>();
        var ignoresWindowPlacement = false;
        for (var index = 0; index < args.Count; index++)
        {
            switch (args[index])
            {
                case "--ignore-window-placement":
                    ignoresWindowPlacement = true;
                    break;
                case "--session" when index + 1 < args.Count:
                    if (SessionSelector.TryParse(args[++index], out var selector, out var sessionError))
                        session = selector;
                    else
                        errors.Add(sessionError);
                    break;
                case "--session":
                    errors.Add($"--session needs a value: a session name, {SessionSelector.LastText} or {SessionSelector.TemporaryText}");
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
        return new LaunchOptions(session, windows, ignoresWindowPlacement);
    }
}
