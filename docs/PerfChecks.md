# Perf checks

Perf checks drive the GUI through scenarios on mass data, eg. a folder of 50,000 files, time every step and compare it with a baseline.
They are there to catch regressions and to reproduce "this is slow" reports, not to fail builds: slower steps only warn.
Failed checks do fail, eg. a list that does not virtualize, a step that times out or a crash.

```powershell
./tools/perf-check.ps1
./tools/perf-check.ps1 -Scenario sort -Repeat 1
./tools/perf-check.ps1 -Mode all -UpdateBaseline
./tools/perf-check.ps1 -Scale 0.1 -NoRecords
```

| Parameter | Meaning |
|---|---|
| `-Mode headless\|window\|all` | `headless` (default) lays out and renders without drawing. `window` shows real windows on the desktop, without taking the focus, and also measures frames. |
| `-Scenario TEXT` | Runs only scenarios whose name contains `TEXT`; several are allowed. |
| `-Repeat N` | Runs each scenario `N` times, default 3, and reports the median. |
| `-Scale FACTOR` | Scales the mass data, eg. `0.1` for a quick run. Timings of different scales are kept apart. |
| `-Timeout SECONDS` | How long a step may take before it fails, default 120. |
| `-UpdateBaseline` | Stores this run as the new baseline, see below. |
| `-NoRecords` | Neither compares with nor adds to `perf/`, eg. while writing a scenario. |

The script builds `Cellini.Client.AvlGui.PerfCheck` in Release and runs it once per mode. It can also be run directly; an invalid option prints its usage.

## What is measured

Each step of a scenario records:

- **Duration**: from the action, eg. clicking a column header, until its result is shown, checked after every rendered frame.
- **UI stall**: the longest time the UI thread was blocked during the step, ie. about the worst input lag. A background thread posts a job every 5 ms and measures how late it runs.
- **Frame** (window mode only): the longest time between two rendered frames.

Durations include the app's own delays, if any. The node graph applies changesets without a debounce, unlike the old node store, which waited 150 ms.

## Records

`perf/` holds the records, both meant to be committed:

- `baseline.csv`: the timings each step is compared with, per machine, client (`avalonia-headless`, `avalonia-window`) and scale.
  A step warns as `SLOWER` if a metric is 25% and 20 ms above its baseline. The git history of this file shows how performance changed.
- `results.csv`: every run, with time, commit (`+dirty` for uncommitted changes) and machine.

Timings only compare on the same machine, so each machine has its own baseline rows. Update the baseline after an intended change, eg. a fix that made a step faster, or once a new scenario exists.

## Projects

| Project | Purpose |
|---|---|
| `Cellini.Testkit` | Client independent: the synthetic tree (`Synthetic.SyntheticCanonicalNodeProvider`, `SyntheticFolder`), the scenarios (`Perf.PerfScenarios`), the runner and the records. The runner builds and starts a runtime per scenario run over the synthetic tree, without a desktop shell (`Hosting.TestHosts`), and hands its services to the client. References `Cellini.Core`, `Cellini.UI` and `Cellini.RT` only. |
| `Cellini.Client.AvlGui.PerfCheck` | Runs the scenarios on Avalonia: implements `IPerfClient` with a `MainWindow` per scenario run, preferences in memory. |

A later client, eg. the web GUI, gets its own perf check project implementing `IPerfClient` and reuses the scenarios.

## Adding a scenario

Add a `PerfScenario` to `PerfScenarios.All` in `Cellini.Testkit`:

```csharp
new("folder-content/rename", "Renames a file in the huge folder", RenameInHugeFolderAsync),

private static async Task RenameInHugeFolderAsync(PerfScenarioRun run)
{
    // Unmeasured preparation
    if (!await run.OpenAsync(PerfTrees.HugePath, HugeItemCount(run)))
        return;
    // Measured: the action, then rendering until the condition holds
    await run.MeasureAsync("rename", () => ..., () => ...);
    // Structural checks fail the perf check
    run.CheckRealizedFolderContentItems(PerfScenarios.MaxRealizedItemCount, "After renaming");
}
```

- Prefer changing view models directly (sorting, view mode, expanding). Add a method to `IPerfClient` for what only a view can do, eg. scrolling, and implement it in every client.
- The standard tree is `PerfTrees.Standard`: `huge` (50,000 files, 50 folders), `many-folders` (5,000 folders, 100 files) and `small` (20 files). Pass another `SyntheticFolder` tree to the `PerfScenario` constructor for other shapes; scale its counts with `PerfScale.Count`.
- `SyntheticCanonicalNodeProvider.ChangeFiles` adds and removes files of a folder and reports them as a changeset, like a file system watcher would.
- Names and step ids are the keys of the records; renaming one starts a new baseline.
- For a new paradigm, add scenarios that open the paradigm on large data.

## Slow disks in the app

To see how the app itself behaves while discovery is slow, eg. its loading spinners, start it with `--dev-min-discovery-time`, see [CommandLine.md](CommandLine.md#development).
