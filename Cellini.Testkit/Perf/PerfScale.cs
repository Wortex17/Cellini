using System.Globalization;

namespace Cellini.Testkit.Perf;

/// <summary>
/// Scales the mass data of scenarios, eg. <c>0.1</c> for a quick run with a tenth of the items
/// </summary>
/// <remarks>Timings of different scales are not comparable, so reports and baselines keep them apart.</remarks>
public readonly record struct PerfScale(double Factor)
{
    public static PerfScale Full { get; } = new(1.0);

    /// <returns><paramref name="fullCount"/> scaled, at least 1</returns>
    public int Count(int fullCount) => Math.Max(1, (int)Math.Round(fullCount * Factor));

    public override string ToString() => Factor.ToString("0.###", CultureInfo.InvariantCulture);
}
