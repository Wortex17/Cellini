using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

namespace Cellini.Core.Logging;

/// <summary>
/// Sets up logging for a Cellini process from its command line, using the <c>Logging</c> configuration section known from ASP.NET Core. See docs/Logging.md.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>--log-level LEVEL</c> sets the default level, ie. <c>Logging:LogLevel:Default</c>.</item>
/// <item><c>--Logging:KEY=VALUE</c> or <c>--Logging:KEY VALUE</c> sets any key of the section, eg. <c>--Logging:LogLevel:Cellini.GUILib.Sessions=Debug</c>.</item>
/// </list>
/// Logs to the console and, while a debugger is attached, to the debugger. The default level is <see cref="LogLevel.Information"/>, unless the client sets another one.
/// </remarks>
public static class LoggingCommandLine
{
    public const string Usage =
        """
        --log-level Trace|Debug|Information|Warning|Error|Critical|None
                                Logs messages of this level and above. Defaults to Information.
        --Logging:LogLevel:CATEGORY=LEVEL
                                Sets the level of a log category and those below it, eg. --Logging:LogLevel:Cellini.GUILib.Sessions=Debug
        """;

    public const string LogLevelOption = "--log-level";

    /// <summary>
    /// Reads the logging options from <paramref name="args"/>. Arguments it does not know are skipped, as they belong to the client.
    /// </summary>
    /// <param name="defaultValues">Keys of the section the client sets unless <paramref name="args"/> do, eg. <c>LogLevel:Avalonia</c> to keep a chatty library quiet</param>
    /// <param name="errors">One message per invalid option; the option is skipped</param>
    /// <returns>The <c>Logging</c> section, with keys relative to it, eg. <c>LogLevel:Default</c></returns>
    public static IConfiguration ReadConfiguration(IReadOnlyList<string> args, IReadOnlyDictionary<string, string?>? defaultValues, out List<string> errors)
    {
        errors = [];
        var values = new Dictionary<string, string?>(BaseValues, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in defaultValues ?? new Dictionary<string, string?>())
            values[key] = value;
        for (var index = 0; index < args.Count; index++)
        {
            var arg = args[index];
            if (arg == LogLevelOption)
            {
                if (index + 1 < args.Count)
                    AddValue(values, DefaultLevelKey, args[++index], LogLevelOption, errors);
                else
                    errors.Add($"{LogLevelOption} needs a value: {string.Join(", ", Enum.GetNames<LogLevel>())}");
                continue;
            }
            if (!arg.StartsWith(SectionPrefix, StringComparison.OrdinalIgnoreCase))
                continue;

            var separatorIndex = arg.IndexOf('=');
            if (separatorIndex >= 0)
                AddValue(values, arg[SectionPrefix.Length..separatorIndex], arg[(separatorIndex + 1)..], arg, errors);
            else if (index + 1 < args.Count)
                AddValue(values, arg[SectionPrefix.Length..], args[++index], arg, errors);
            else
                errors.Add($"{arg} needs a value, eg. {arg}=Debug");
        }
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    /// <summary>
    /// Creates the logger factory of a Cellini process, configured by the logging options in <paramref name="args"/>
    /// </summary>
    /// <param name="defaultValues">See <see cref="ReadConfiguration"/></param>
    /// <param name="standardErrorThreshold">
    /// Messages of this level and above go to the standard error stream, the others to the standard output.
    /// <see cref="LogLevel.Trace"/> for command line tools, whose standard output is their result.
    /// </param>
    /// <param name="errors">One message per invalid option; log them once the factory is created</param>
    /// <remarks>Dispose the factory when the process ends, so the console logger writes out all queued messages.</remarks>
    public static ILoggerFactory CreateLoggerFactory(IReadOnlyList<string> args, IReadOnlyDictionary<string, string?>? defaultValues, LogLevel standardErrorThreshold,
        out List<string> errors)
    {
        var clientValues = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Console:LogToStandardErrorThreshold"] = standardErrorThreshold.ToString(),
        };
        foreach (var (key, value) in defaultValues ?? new Dictionary<string, string?>())
            clientValues[key] = value;
        var configuration = ReadConfiguration(args, clientValues, out errors);
        // The console options come from the configuration, so the command line may change them
        return LoggerFactory.Create(builder => builder
            .AddConfiguration(configuration)
            .AddConsole()
            .AddDebug());
    }

    private const string SectionPrefix = "--Logging:";
    private const string DefaultLevelKey = "LogLevel:Default";

    // Like the Logging section of an appsettings.json
    private static readonly Dictionary<string, string?> BaseValues = new()
    {
        [DefaultLevelKey] = nameof(LogLevel.Information),
        ["Console:FormatterName"] = ConsoleFormatterNames.Simple,
        ["Console:FormatterOptions:SingleLine"] = "true",
        ["Console:FormatterOptions:TimestampFormat"] = "HH:mm:ss.fff ",
    };

    private static void AddValue(Dictionary<string, string?> values, string key, string value, string option, List<string> errors)
    {
        if (key.Length == 0 || key.EndsWith(':'))
        {
            errors.Add($"{option} needs a key after {SectionPrefix}, eg. {SectionPrefix}LogLevel:Default=Debug");
            return;
        }
        // Levels are checked here, as the logger factory would throw on the first message of the category instead
        var isLevel = key.StartsWith("LogLevel:", StringComparison.OrdinalIgnoreCase) || key.Contains(":LogLevel:", StringComparison.OrdinalIgnoreCase);
        if (isLevel && !(Enum.TryParse<LogLevel>(value, ignoreCase: true, out var level) && Enum.IsDefined(level) && !int.TryParse(value, out _)))
        {
            errors.Add($"{option}: '{value}' is no log level. Use one of {string.Join(", ", Enum.GetNames<LogLevel>())}.");
            return;
        }
        values[key] = value;
    }
}
