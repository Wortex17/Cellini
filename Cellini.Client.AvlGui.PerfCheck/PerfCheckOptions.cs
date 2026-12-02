using System.Globalization;
using Cellini.Testkit.Perf;

namespace Cellini.Client.AvlGui.PerfCheck;

/// <summary>
/// Command line options of the perf check, see <see cref="Usage"/>
/// </summary>
internal sealed record PerfCheckOptions
{
    public const string Usage =
        """
        Cellini.Client.AvlGui.PerfCheck [--mode headless|window] [--scenario TEXT]... [--repeat N] [--scale FACTOR] [--timeout SECONDS]
                                  [--records FOLDER [--update-baseline]] [--commit TEXT] [--machine NAME] [--list]
          --mode            headless (default) lays out without drawing; window shows real windows on the desktop and measures frames
          --scenario        Runs only scenarios whose name contains TEXT; may be given several times
          --repeat          Runs each scenario N times and reports the median, default 3
          --scale           Scales the mass data, eg. 0.1 for a quick run, default 1
          --timeout         Seconds a step may take before it fails, default 120
          --records         Folder of baseline.csv, compared against, and results.csv, which every run is added to
          --update-baseline Stores this run as the baseline of its machine, client, scale and scenarios
          --commit          The measured source revision, for results.csv
          --machine         The machine name for baseline and results, default the computer name
          --list            Lists the scenarios and exits
        Exit codes: 0 done (slower steps only warn), 1 invalid options, 2 failed checks, timeouts or crashes
        """;

    public bool IsHeadless { get; init; } = true;

    public List<string> ScenarioFilters { get; } = [];

    public int RepeatCount { get; init; } = 3;

    public PerfScale Scale { get; init; } = PerfScale.Full;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(2);

    public string? RecordsFolder { get; init; }

    public bool UpdatesBaseline { get; init; }

    public string Commit { get; init; } = "unknown";

    public string MachineName { get; init; } = Environment.MachineName;

    public bool ListsScenarios { get; init; }

    public IReadOnlyList<PerfScenario> SelectScenarios()
    {
        return ScenarioFilters.Count == 0
            ? PerfScenarios.All
            : [.. PerfScenarios.All.Where(scenario => ScenarioFilters.Any(filter => scenario.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))];
    }

    public static bool TryParse(IReadOnlyList<string> args, out PerfCheckOptions options, out string error)
    {
        options = new PerfCheckOptions();
        error = "";
        for (var index = 0; index < args.Count; index++)
        {
            var option = args[index];
            if (option is "--update-baseline")
            {
                options = options with { UpdatesBaseline = true };
                continue;
            }
            if (option is "--list")
            {
                options = options with { ListsScenarios = true };
                continue;
            }
            if (index + 1 >= args.Count)
            {
                error = $"{option} is unknown or needs a value";
                return false;
            }
            var value = args[++index];
            switch (option)
            {
                case "--mode" when value is "headless" or "window":
                    options = options with { IsHeadless = value == "headless" };
                    break;
                case "--scenario":
                    options.ScenarioFilters.Add(value);
                    break;
                case "--repeat" when int.TryParse(value, CultureInfo.InvariantCulture, out var repeatCount) && repeatCount > 0:
                    options = options with { RepeatCount = repeatCount };
                    break;
                case "--scale" when double.TryParse(value, CultureInfo.InvariantCulture, out var factor) && factor > 0:
                    options = options with { Scale = new PerfScale(factor) };
                    break;
                case "--timeout" when double.TryParse(value, CultureInfo.InvariantCulture, out var seconds) && seconds > 0:
                    options = options with { Timeout = TimeSpan.FromSeconds(seconds) };
                    break;
                case "--records":
                    options = options with { RecordsFolder = value };
                    break;
                case "--commit":
                    options = options with { Commit = value };
                    break;
                case "--machine":
                    options = options with { MachineName = value };
                    break;
                default:
                    error = $"{option} {value} is unknown or invalid";
                    return false;
            }
        }
        if (options.UpdatesBaseline && options.RecordsFolder is null)
        {
            error = "--update-baseline needs --records";
            return false;
        }
        return true;
    }
}
