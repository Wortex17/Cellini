using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Cellini.Client.AvlGui;
using Cellini.Testkit.Perf;

namespace Cellini.Client.AvlGui.PerfCheck;

/// <summary>
/// Runs the perf scenarios of <c>Cellini.Testkit</c> against the Avalonia client, prints the timings next to the baseline and records them. See docs/PerfChecks.md.
/// </summary>
/// <remarks>Usually started by <c>tools/perf-check.ps1</c>. One process runs one mode, as Avalonia can only be set up once per process.</remarks>
internal static class Program
{
    public static int Main(string[] args)
    {
        if (!PerfCheckOptions.TryParse(args, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine(PerfCheckOptions.Usage);
            return 1;
        }
        var scenarios = options.SelectScenarios();
        if (options.ListsScenarios)
        {
            foreach (var scenario in scenarios)
                Console.WriteLine($"{scenario.Name,-44} {scenario.Description}");
            return 0;
        }
        if (scenarios.Count == 0)
        {
            Console.Error.WriteLine($"No scenario matches {string.Join(", ", options.ScenarioFilters)}; see --list");
            return 1;
        }

        // Sets up the app without its desktop lifetime, so no session is opened; the windows are created per scenario run
        var builder = AppBuilder.Configure<App>();
        builder = options.IsHeadless ? builder.UseHeadless(new AvaloniaHeadlessPlatformOptions()) : builder.UsePlatformDetect();
        builder.SetupWithoutStarting();
        // The browser captures the context to raise its events on the UI thread
        AvaloniaSynchronizationContext.InstallIfNeeded();

        PerfReport? report = null;
        Exception? crash = null;
        using var mainLoop = new CancellationTokenSource();
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                report = await PerfRunner.RunAsync(new AvaloniaPerfClientFactory(options.IsHeadless), scenarios, options.RepeatCount, options.Scale, options.Timeout, Console.Out);
            }
            catch (Exception exception)
            {
                crash = exception;
            }
            finally
            {
                mainLoop.Cancel();
            }
        });
        Dispatcher.UIThread.MainLoop(mainLoop.Token);

        if (report is null)
        {
            Console.Error.WriteLine($"The perf check crashed: {crash}");
            return 2;
        }
        return Record(report, options);
    }

    private static int Record(PerfReport report, PerfCheckOptions options)
    {
        var baselineFilePath = options.RecordsFolder is null ? null : Path.Combine(options.RecordsFolder, "baseline.csv");
        var baseline = baselineFilePath is null ? [] : PerfRecords.LoadBaseline(baselineFilePath);
        var comparisons = PerfRecords.Compare(report, baseline, options.MachineName);
        PerfRecords.Print(Console.Out, report, comparisons, options.MachineName);

        if (options.RecordsFolder is { } recordsFolder)
        {
            var historyFilePath = Path.Combine(recordsFolder, "results.csv");
            PerfRecords.AppendHistory(historyFilePath, report, options.MachineName, options.Commit, DateTimeOffset.Now);
            Console.WriteLine();
            Console.WriteLine($"Added the results to {Path.GetFullPath(historyFilePath)}");
            if (options.UpdatesBaseline)
            {
                PerfRecords.UpdateBaseline(baselineFilePath!, report, options.MachineName);
                Console.WriteLine($"Updated the baseline in {Path.GetFullPath(baselineFilePath!)}");
            }
        }
        return report.Failures.Count > 0 ? 2 : 0;
    }
}
