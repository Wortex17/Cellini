using System.Diagnostics;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Cellini.GUILib.Threading;
using Cellini.GUILib.Widgets;
using Cellini.Testkit.Synthetic;

namespace Cellini.Testkit.Perf;

/// <summary>
/// One run of a <see cref="PerfScenario"/> on a fresh client: measures its steps and collects failed checks.
/// </summary>
/// <remarks>Used on the client's UI thread only.</remarks>
public sealed class PerfScenarioRun
{
    public PerfScenario Scenario { get; }

    public IPerfClient Client { get; }

    public FacetBrowserWidgetViewModel Browser => Client.Browser;

    public SyntheticNodeProvider Provider { get; }

    public INodeStore Store { get; }

    public PerfScale Scale { get; }

    /// <summary>
    /// How long a step or wait may take before it counts as failed
    /// </summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(2);

    public IReadOnlyList<PerfStepResult> Steps => _steps;

    /// <summary>
    /// Messages of the checks that did not hold and of steps that timed out
    /// </summary>
    public IReadOnlyList<string> Failures => _failures;

    public PerfScenarioRun(PerfScenario scenario, IPerfClient client, SyntheticNodeProvider provider, INodeStore store, PerfScale scale, IUIDispatcher dispatcher)
    {
        Scenario = scenario;
        Client = client;
        Provider = provider;
        Store = store;
        Scale = scale;
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Runs <paramref name="action"/>, then lets the client render until <paramref name="isDone"/> holds, and records how long that took
    /// </summary>
    /// <param name="step">Stable id of the step within the scenario, eg. <c>sort-by-size</c></param>
    /// <param name="isDone">Whether the result of the action is shown; checked after every rendered frame</param>
    /// <returns>Whether the step finished in time</returns>
    public async Task<bool> MeasureAsync(string step, Func<Task> action, Func<bool> isDone)
    {
        using var stallProbe = new UIStallProbe(_dispatcher);
        var frameRecording = Client.StartFrameRecording();
        var stopwatch = Stopwatch.StartNew();

        await action();
        var isFinished = await RenderUntilAsync(isDone, stopwatch);
        var duration = stopwatch.Elapsed;

        var longestStall = stallProbe.Stop();
        var frames = frameRecording?.Stop();
        _steps.Add(new PerfStepResult(step, duration, longestStall, frames?.LongestFrame, !isFinished));
        if (!isFinished)
            _failures.Add($"{step}: not done after {Timeout.TotalSeconds:0}s");
        return isFinished;
    }

    /// <inheritdoc cref="MeasureAsync(string, Func{Task}, Func{bool})"/>
    public Task<bool> MeasureAsync(string step, Action action, Func<bool> isDone) => MeasureAsync(step, () =>
    {
        action();
        return Task.CompletedTask;
    }, isDone);

    /// <summary>
    /// Lets the client render until <paramref name="isDone"/> holds, without measuring, eg. to prepare a step
    /// </summary>
    /// <param name="what">What is waited for, for the failure message</param>
    /// <returns>Whether it held in time</returns>
    public async Task<bool> WaitUntilAsync(string what, Func<bool> isDone)
    {
        var isFinished = await RenderUntilAsync(isDone, Stopwatch.StartNew());
        if (!isFinished)
            _failures.Add($"Waiting for {what}: not done after {Timeout.TotalSeconds:0}s");
        return isFinished;
    }

    /// <summary>
    /// Navigates to <paramref name="path"/> and waits until its content is shown, without measuring
    /// </summary>
    public Task<bool> OpenAsync(NodePath path, int expectedItemCount)
    {
        _ = Browser.NavigateAsync(path);
        return WaitUntilAsync($"{path} to load", () => IsShowing(path, expectedItemCount));
    }

    /// <returns>Whether the browser is at <paramref name="path"/>, done loading and shows <paramref name="expectedItemCount"/> items</returns>
    public bool IsShowing(NodePath path, int expectedItemCount)
    {
        var browser = Browser.Browser;
        return browser.LocationPath == path && browser.LocationNode is not null && !Browser.FolderContent.IsLoading && Browser.FolderContent.Items.Count == expectedItemCount;
    }

    /// <summary>
    /// Records a failure if <paramref name="condition"/> does not hold. The scenario goes on.
    /// </summary>
    public void Check(bool condition, string message)
    {
        if (!condition)
            _failures.Add(message);
    }

    /// <summary>
    /// Records a failure if the folder content holds more than <paramref name="maxCount"/> item views, ie. does not virtualize
    /// </summary>
    public void CheckRealizedFolderContentItems(int maxCount, string when)
    {
        var count = Client.CountRealizedFolderContentItems();
        Check(count <= maxCount, $"{when}: the folder content holds {count} item views, expected at most {maxCount}");
    }

    private async Task<bool> RenderUntilAsync(Func<bool> isDone, Stopwatch stopwatch)
    {
        while (true)
        {
            await Client.RenderAsync();
            if (isDone())
                return true;
            if (stopwatch.Elapsed >= Timeout)
                return false;
            // Waits for background work, eg. discovery, without spinning the UI thread
            await Task.Delay(1);
        }
    }

    private readonly IUIDispatcher _dispatcher;
    private readonly List<PerfStepResult> _steps = [];
    private readonly List<string> _failures = [];
}

/// <param name="Step">Id of the step within its scenario</param>
/// <param name="Duration">From the start of the action until its result was shown</param>
/// <param name="LongestUIStall">The longest time the UI thread was blocked during the step</param>
/// <param name="LongestFrame">The longest time between two rendered frames, <c>null</c> if the client renders none, eg. when headless</param>
/// <param name="IsTimedOut">Whether the step did not finish in time; its timings are then meaningless</param>
public sealed record PerfStepResult(string Step, TimeSpan Duration, TimeSpan LongestUIStall, TimeSpan? LongestFrame, bool IsTimedOut);
