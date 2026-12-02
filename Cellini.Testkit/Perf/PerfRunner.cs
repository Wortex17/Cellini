using Cellini.Core.Graph;
using Cellini.Testkit.Hosting;
using Cellini.Testkit.Synthetic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cellini.Testkit.Perf;

/// <summary>
/// Runs scenarios on fresh clients, repeats them and sums them up into a <see cref="PerfReport"/>
/// </summary>
public static class PerfRunner
{
    /// <summary>
    /// Runs every scenario <paramref name="repeatCount"/> times, each on a fresh store and client
    /// </summary>
    /// <param name="timeout">How long a step or wait may take before it counts as failed</param>
    /// <param name="log">Gets a line per scenario run, eg. to show progress</param>
    /// <returns>The median of every step over the repeats, and all failures</returns>
    /// <remarks>Call on the clients' UI thread.</remarks>
    public static async Task<PerfReport> RunAsync(IPerfClientFactory clientFactory, IReadOnlyList<PerfScenario> scenarios, int repeatCount, PerfScale scale, TimeSpan timeout, TextWriter log)
    {
        var rows = new List<PerfReportRow>();
        var failures = new List<string>();
        foreach (var scenario in scenarios)
        {
            var stepsByName = new Dictionary<string, List<PerfStepResult>>();
            var stepNames = new List<string>();
            for (var repeat = 1; repeat <= repeatCount; repeat++)
            {
                log.WriteLine($"Running {scenario.Name} ({repeat}/{repeatCount})");
                var run = await RunOnceAsync(clientFactory, scenario, scale, timeout);
                foreach (var step in run.Steps)
                {
                    if (!stepsByName.TryGetValue(step.Step, out var results))
                    {
                        stepsByName.Add(step.Step, results = []);
                        stepNames.Add(step.Step);
                    }
                    results.Add(step);
                }
                foreach (var failure in run.Failures)
                {
                    var message = $"{scenario.Name}: {failure}";
                    if (!failures.Contains(message))
                        failures.Add(message);
                }
            }
            foreach (var stepName in stepNames)
                rows.Add(Summarize(scenario.Name, stepName, stepsByName[stepName]));
        }
        return new PerfReport(clientFactory.ClientName, scale, repeatCount, rows, failures);
    }

    private static async Task<PerfScenarioRun> RunOnceAsync(IPerfClientFactory clientFactory, PerfScenario scenario, PerfScale scale, TimeSpan timeout)
    {
        var provider = new SyntheticCanonicalNodeProvider(scenario.CreateTree(scale));
        // Browsing actions only, so no check opens files or file manager windows
        using var host = TestHosts.CreateSyntheticBuilder(provider).Build();
        await host.StartAsync();
        try
        {
            // Disposed before the runtime stops, as declared after it
            using var client = await clientFactory.CreateAsync(host.Services);
            var run = new PerfScenarioRun(scenario, client, provider, host.Services.GetRequiredService<INodeGraph>(), scale, clientFactory.Dispatcher) { Timeout = timeout };
            try
            {
                await scenario.RunAsync(run);
            }
            catch (Exception exception)
            {
                run.Check(false, $"crashed: {exception}");
            }
            return run;
        }
        finally
        {
            await host.StopAsync();
        }
    }

    private static PerfReportRow Summarize(string scenarioName, string stepName, List<PerfStepResult> results)
    {
        var frames = results.Where(result => result.LongestFrame is not null).Select(result => result.LongestFrame!.Value).ToList();
        return new PerfReportRow(scenarioName, stepName,
            Median(results.Select(result => result.Duration)),
            Median(results.Select(result => result.LongestUIStall)),
            frames.Count == 0 ? null : Median(frames),
            results.Any(result => result.IsTimedOut));
    }

    private static TimeSpan Median(IEnumerable<TimeSpan> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
    }
}

/// <summary>
/// The outcome of a perf check of one client
/// </summary>
/// <param name="ClientName">eg. <c>avalonia-headless</c></param>
/// <param name="RepeatCount">How often each scenario ran; timings are medians over the runs</param>
/// <param name="Failures">Failed checks, timeouts and crashes, each prefixed by its scenario</param>
public sealed record PerfReport(string ClientName, PerfScale Scale, int RepeatCount, IReadOnlyList<PerfReportRow> Rows, IReadOnlyList<string> Failures);

/// <param name="IsTimedOut">Whether the step timed out in any run</param>
public sealed record PerfReportRow(string Scenario, string Step, TimeSpan Duration, TimeSpan LongestUIStall, TimeSpan? LongestFrame, bool IsTimedOut);
