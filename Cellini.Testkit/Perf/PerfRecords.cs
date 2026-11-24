using System.Globalization;

namespace Cellini.Testkit.Perf;

/// <summary>
/// Keeps perf results in CSV files: a baseline to compare against and a history of every run. See docs/PerfChecks.md.
/// </summary>
/// <remarks>
/// Timings are only comparable on the same machine, client and scale, so rows are keyed by those besides scenario and step.
/// Both files are meant to be committed, so the git history of the baseline shows how performance changed.
/// </remarks>
public static class PerfRecords
{
    /// <summary>
    /// A step is slower than its baseline if it takes this much longer, relative and absolute; both must hold, so tiny steps do not warn on noise
    /// </summary>
    public const double SlowerFactor = 1.25;

    /// <inheritdoc cref="SlowerFactor"/>
    public static readonly TimeSpan SlowerMinimumDifference = TimeSpan.FromMilliseconds(20);

    /// <returns>The rows of the baseline file, empty if there is none</returns>
    public static List<PerfBaselineRow> LoadBaseline(string filePath)
    {
        if (!File.Exists(filePath))
            return [];
        return File.ReadAllLines(filePath)
            .Skip(1)
            .Where(line => line.Length > 0)
            .Select(line => line.Split(','))
            .Select(values => new PerfBaselineRow(values[0], values[1], values[2], values[3], values[4],
                ParseMilliseconds(values[5])!.Value, ParseMilliseconds(values[6])!.Value, ParseMilliseconds(values[7])))
            .ToList();
    }

    /// <summary>
    /// Replaces the baseline of the report's machine, client, scale and scenarios with the report, and keeps all other rows
    /// </summary>
    public static void UpdateBaseline(string filePath, PerfReport report, string machineName)
    {
        var scale = report.Scale.ToString();
        var scenarios = report.Rows.Select(row => row.Scenario).ToHashSet();
        var rows = LoadBaseline(filePath)
            .Where(row => !(row.Machine == machineName && row.Client == report.ClientName && row.Scale == scale && scenarios.Contains(row.Scenario)))
            .Concat(report.Rows.Where(row => !row.IsTimedOut)
                .Select(row => new PerfBaselineRow(machineName, report.ClientName, scale, row.Scenario, row.Step, row.Duration, row.LongestUIStall, row.LongestFrame)))
            .OrderBy(row => row.Machine, StringComparer.Ordinal)
            .ThenBy(row => row.Client, StringComparer.Ordinal)
            .ThenBy(row => row.Scale, StringComparer.Ordinal)
            .ThenBy(row => row.Scenario, StringComparer.Ordinal);
        var lines = new List<string> { BaselineHeader };
        lines.AddRange(rows.Select(row => string.Join(',', row.Machine, row.Client, row.Scale, row.Scenario, row.Step,
            FormatMilliseconds(row.Duration), FormatMilliseconds(row.LongestUIStall), FormatMilliseconds(row.LongestFrame))));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
        File.WriteAllLines(filePath, lines);
    }

    /// <summary>
    /// Appends the rows of <paramref name="report"/> to the history file, creating it if needed
    /// </summary>
    /// <param name="commit">The source revision that was measured, eg. <c>abc1234</c> or <c>abc1234+dirty</c></param>
    public static void AppendHistory(string filePath, PerfReport report, string machineName, string commit, DateTimeOffset time)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
        var lines = new List<string>();
        if (!File.Exists(filePath))
            lines.Add(HistoryHeader);
        var timeText = time.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
        lines.AddRange(report.Rows.Select(row => string.Join(',', timeText, commit, machineName, report.ClientName, report.Scale, row.Scenario, row.Step,
            FormatMilliseconds(row.Duration), FormatMilliseconds(row.LongestUIStall), FormatMilliseconds(row.LongestFrame), row.IsTimedOut ? "true" : "false")));
        File.AppendAllLines(filePath, lines);
    }

    /// <summary>
    /// Compares every row of the report with its baseline
    /// </summary>
    public static List<PerfComparison> Compare(PerfReport report, IReadOnlyList<PerfBaselineRow> baseline, string machineName)
    {
        var scale = report.Scale.ToString();
        var baselineByStep = baseline
            .Where(row => row.Machine == machineName && row.Client == report.ClientName && row.Scale == scale)
            .ToDictionary(row => (row.Scenario, row.Step));
        return report.Rows.Select(row =>
        {
            baselineByStep.TryGetValue((row.Scenario, row.Step), out var baselineRow);
            var slowerMetrics = new List<string>();
            var fasterMetrics = new List<string>();
            if (baselineRow is not null && !row.IsTimedOut)
            {
                Classify("duration", row.Duration, baselineRow.Duration, slowerMetrics, fasterMetrics);
                Classify("UI stall", row.LongestUIStall, baselineRow.LongestUIStall, slowerMetrics, fasterMetrics);
                if (row.LongestFrame is { } frame && baselineRow.LongestFrame is { } baselineFrame)
                    Classify("frame", frame, baselineFrame, slowerMetrics, fasterMetrics);
            }
            return new PerfComparison(row, baselineRow, slowerMetrics, fasterMetrics);
        }).ToList();
    }

    /// <summary>
    /// Prints the report as a table with the baseline, then warnings for slower steps and the failures
    /// </summary>
    /// <returns>Number of steps that are slower than their baseline</returns>
    public static int Print(TextWriter writer, PerfReport report, IReadOnlyList<PerfComparison> comparisons, string machineName)
    {
        writer.WriteLine();
        writer.WriteLine($"Perf check of {report.ClientName} on {machineName}, scale {report.Scale}, median of {report.RepeatCount} runs");
        writer.WriteLine($"{"Scenario / step",-56} {"Duration",10} {"UI stall",10} {"Frame",10}   Baseline (duration, UI stall, frame)");
        foreach (var comparison in comparisons)
        {
            var row = comparison.Row;
            var baselineText = comparison.Baseline is { } baselineRow
                ? $"{FormatDisplay(baselineRow.Duration)}, {FormatDisplay(baselineRow.LongestUIStall)}, {FormatDisplay(baselineRow.LongestFrame)}"
                : "none";
            var flag = row.IsTimedOut ? "  TIMEOUT" : comparison.IsSlower ? "  SLOWER" : comparison.IsFaster ? "  faster" : "";
            writer.WriteLine($"{row.Scenario + " / " + row.Step,-56} {FormatDisplay(row.Duration),10} {FormatDisplay(row.LongestUIStall),10} {FormatDisplay(row.LongestFrame),10}   {baselineText}{flag}");
        }

        var slower = comparisons.Where(comparison => comparison.IsSlower).ToList();
        if (slower.Count > 0)
        {
            writer.WriteLine();
            foreach (var comparison in slower)
                writer.WriteLine($"WARNING {comparison.Row.Scenario} / {comparison.Row.Step} is slower than its baseline: {string.Join(", ", comparison.SlowerMetrics)}");
        }
        if (report.Failures.Count > 0)
        {
            writer.WriteLine();
            foreach (var failure in report.Failures)
                writer.WriteLine($"FAILED {failure}");
        }
        return slower.Count;
    }

    private static void Classify(string metric, TimeSpan value, TimeSpan baseline, List<string> slowerMetrics, List<string> fasterMetrics)
    {
        if (value > baseline * SlowerFactor && value - baseline > SlowerMinimumDifference)
            slowerMetrics.Add($"{metric} {FormatDisplay(value)} instead of {FormatDisplay(baseline)}");
        else if (value * SlowerFactor < baseline && baseline - value > SlowerMinimumDifference)
            fasterMetrics.Add($"{metric} {FormatDisplay(value)} instead of {FormatDisplay(baseline)}");
    }

    private static string FormatMilliseconds(TimeSpan? value) => value is { } time ? time.TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture) : "";

    private static TimeSpan? ParseMilliseconds(string text)
        => text.Length == 0 ? null : TimeSpan.FromMilliseconds(double.Parse(text, CultureInfo.InvariantCulture));

    private static string FormatDisplay(TimeSpan? value) => value is { } time ? $"{time.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture)} ms" : "-";

    private const string BaselineHeader = "machine,client,scale,scenario,step,durationMs,longestUIStallMs,longestFrameMs";
    private const string HistoryHeader = "time,commit,machine,client,scale,scenario,step,durationMs,longestUIStallMs,longestFrameMs,timedOut";
}

/// <summary>
/// The stored timings of a step, see <see cref="PerfRecords.LoadBaseline"/>
/// </summary>
public sealed record PerfBaselineRow(string Machine, string Client, string Scale, string Scenario, string Step, TimeSpan Duration, TimeSpan LongestUIStall, TimeSpan? LongestFrame);

/// <param name="Baseline">The stored timings of the step, <c>null</c> if it has none yet</param>
/// <param name="SlowerMetrics">Metrics that got slower, as text, eg. <c>duration 812 ms instead of 507 ms</c></param>
public sealed record PerfComparison(PerfReportRow Row, PerfBaselineRow? Baseline, IReadOnlyList<string> SlowerMetrics, IReadOnlyList<string> FasterMetrics)
{
    public bool IsSlower => SlowerMetrics.Count > 0;

    public bool IsFaster => !IsSlower && FasterMetrics.Count > 0;
}
