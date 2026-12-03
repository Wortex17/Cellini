using Cellini.Core.Sessions;

namespace Cellini.Core.Preferences;

/// <summary>
/// What the command line says about preferences and sessions, read by the runtime when it is built. See docs/CommandLine.md.
/// </summary>
/// <param name="Session">The session to open, <c>--session</c>; <c>null</c> to let the app preference decide.</param>
/// <param name="IsReadOnly"><c>--preferences readonly</c>: keep preferences in memory only, never write them.</param>
/// <param name="CleansUpTemporarySessions"><c>--cleanup-temp-sessions=0|1</c>; <c>null</c> for the default, see <see cref="ShouldCleanUpTemporarySessions"/>.</param>
/// <param name="Overrides">Values of <c>--Preferences:...</c>, which override stored ones for this launch.</param>
public sealed record PreferenceLaunchOptions(UserSessionSelector? Session, bool IsReadOnly, bool? CleansUpTemporarySessions, PreferenceOverrides Overrides)
{
    public const string Usage =
        """
        --session NAME|:last|:temp|:temp:NAME|:temp:last
                                The session to open. Default: the app preference sessions.startWith, else the session used last, else default.
        --preferences readonly  Keeps all preferences in memory, never writes them and takes no locks.
        --cleanup-temp-sessions=0|1
                                Skips or forces deleting stale temporary sessions at start. Default: on, off in read-only mode.
        --Preferences:App:KEY=VALUE, --Preferences:Session:KEY=VALUE, --Preferences:Client:KIND:KEY=VALUE
                                Overrides a preference for this launch, eg. --Preferences:App:appearance.themeMode=Dark. Never saved.
        """;

    /// <returns>Options that change nothing</returns>
    public static PreferenceLaunchOptions None { get; } = new(null, IsReadOnly: false, CleansUpTemporarySessions: null, PreferenceOverrides.None);

    /// <returns>Whether stale temporary sessions are cleaned up at start: by default yes, except in read-only mode</returns>
    public bool ShouldCleanUpTemporarySessions => CleansUpTemporarySessions ?? !IsReadOnly;

    /// <summary>
    /// Reads the options from <paramref name="args"/>. Arguments it does not know are skipped, as they belong to others.
    /// </summary>
    /// <param name="errors">One message per invalid option; the option is skipped</param>
    public static PreferenceLaunchOptions Parse(IReadOnlyList<string> args, out List<string> errors)
    {
        errors = [];
        UserSessionSelector? session = null;
        var isReadOnly = false;
        bool? cleansUp = null;
        var app = new Dictionary<string, string>();
        var sessionOverrides = new Dictionary<string, string>();
        var client = new Dictionary<string, Dictionary<string, string>>();
        for (var index = 0; index < args.Count; index++)
        {
            var arg = args[index];
            if (arg == SessionOption)
            {
                if (index + 1 >= args.Count)
                    errors.Add($"{SessionOption} needs a value: {UserSessionSelector.Syntax}");
                else if (UserSessionSelector.TryParse(args[++index], out var selector, out var error))
                    session = selector;
                else
                    errors.Add(error);
            }
            else if (arg == PreferencesOption)
            {
                if (index + 1 < args.Count && args[index + 1] == "readonly")
                {
                    index++;
                    isReadOnly = true;
                }
                else
                {
                    errors.Add($"{PreferencesOption} needs the value readonly");
                }
            }
            else if (arg.StartsWith(CleanupOption + "=", StringComparison.Ordinal))
            {
                cleansUp = arg[(CleanupOption.Length + 1)..] switch
                {
                    "0" => false,
                    "1" => true,
                    var value => AddError(errors, $"{CleanupOption} takes 0 or 1, not '{value}'"),
                };
            }
            else if (arg.StartsWith(OverridePrefix, StringComparison.Ordinal))
            {
                ReadOverride(arg[OverridePrefix.Length..], arg, app, sessionOverrides, client, errors);
            }
        }
        var overrides = new PreferenceOverrides(app, sessionOverrides, client.ToDictionary(pair => pair.Key, pair => (IReadOnlyDictionary<string, string>)pair.Value));
        return new PreferenceLaunchOptions(session, isReadOnly, cleansUp, overrides);
    }

    public const string SessionOption = "--session";
    public const string PreferencesOption = "--preferences";
    public const string CleanupOption = "--cleanup-temp-sessions";

    private const string OverridePrefix = "--Preferences:";

    private static bool? AddError(List<string> errors, string error)
    {
        errors.Add(error);
        return null;
    }

    /// <param name="text">The option after <c>--Preferences:</c>, eg. <c>Client:avlgui:browser.showHidden=true</c></param>
    private static void ReadOverride(string text, string arg, Dictionary<string, string> app, Dictionary<string, string> session,
        Dictionary<string, Dictionary<string, string>> client, List<string> errors)
    {
        var separatorIndex = text.IndexOf('=');
        if (separatorIndex <= 0)
        {
            errors.Add($"{arg} needs a key and a value, eg. {OverridePrefix}App:appearance.themeMode=Dark");
            return;
        }
        var target = text[..separatorIndex];
        var value = text[(separatorIndex + 1)..];
        var parts = target.Split(':', 3);
        switch (parts)
        {
            case ["App", var path] when path.Length > 0:
                app[path] = value;
                break;
            case ["Session", var path] when path.Length > 0:
                session[path] = value;
                break;
            case ["Client", var kind, var path] when kind.Length > 0 && path.Length > 0:
                if (!client.TryGetValue(kind, out var paths))
                    client.Add(kind, paths = []);
                paths[path] = value;
                break;
            default:
                errors.Add($"{arg} names no layer. Use {OverridePrefix}App:KEY=VALUE, {OverridePrefix}Session:KEY=VALUE or {OverridePrefix}Client:KIND:KEY=VALUE.");
                break;
        }
    }
}

/// <summary>
/// Values given on the command line per layer, by path, as text; JSON for anything but strings. See <see cref="IPreferenceStore"/>.
/// </summary>
public sealed record PreferenceOverrides(
    IReadOnlyDictionary<string, string> App,
    IReadOnlyDictionary<string, string> Session,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Client)
{
    public static PreferenceOverrides None { get; } = new(new Dictionary<string, string>(), new Dictionary<string, string>(), new Dictionary<string, IReadOnlyDictionary<string, string>>());

    /// <returns>The overrides of the ClientPreferences of <paramref name="clientKind"/>, none if there are none</returns>
    public IReadOnlyDictionary<string, string> ForClient(string clientKind) => Client.TryGetValue(clientKind, out var paths) ? paths : new Dictionary<string, string>();
}
