using Cellini.Testkit.Synthetic;

namespace Cellini.Testkit.Perf;

/// <summary>
/// A perf and stress check: builds a synthetic tree, then drives a client through measured steps and checks.
/// </summary>
/// <remarks>
/// Add one whenever something is slow or might get slow, eg. a new paradigm on a large folder, and list it in <see cref="PerfScenarios.All"/>.
/// Scenarios are client independent: they work on Cellini.UI view models and <see cref="IPerfClient"/>, so every client can run them.
/// See docs/PerfChecks.md.
/// </remarks>
/// <param name="name">Stable id for reports and baselines, eg. <c>folder-content/open</c>. Renaming it starts a new baseline. No commas.</param>
/// <param name="run">Prepares with unmeasured waits, measures steps with <see cref="PerfScenarioRun.MeasureAsync(string, Func{Task}, Func{bool})"/> and checks with <see cref="PerfScenarioRun.Check"/></param>
/// <param name="createTree">The tree to browse; <c>null</c> for <see cref="PerfTrees.Standard"/></param>
public sealed class PerfScenario(string name, string description, Func<PerfScenarioRun, Task> run, Func<PerfScale, SyntheticFolder>? createTree = null)
{
    public string Name { get; } = name;

    public string Description { get; } = description;

    public SyntheticFolder CreateTree(PerfScale scale) => (createTree ?? PerfTrees.Standard)(scale);

    public Task RunAsync(PerfScenarioRun scenarioRun) => run(scenarioRun);

    public override string ToString() => Name;
}
