using System.Globalization;

namespace Cellini.Core.Development;

/// <summary>
/// How long a discovery call should take at least, eg. to see how the app behaves on a slow or busy disk.
/// Each call picks a duration between <see cref="Shortest"/> and <see cref="Longest"/>.
/// </summary>
/// <remarks>Used by <see cref="MinimumListingTimeCanonicalNodeProvider"/>. Written as <c>1500ms</c>, <c>2s</c> or a range like <c>500ms-3s</c>.</remarks>
public sealed record MinimumDiscoveryTime
{
    public const string Syntax = "DURATION[-DURATION], eg. 1500ms, 2s or 500ms-3s";

    public TimeSpan Shortest { get; }

    public TimeSpan Longest { get; }

    public MinimumDiscoveryTime(TimeSpan shortest, TimeSpan longest)
    {
        if (shortest < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(shortest), shortest, $"{nameof(shortest)} must not be negative.");
        if (longest < shortest)
            throw new ArgumentOutOfRangeException(nameof(longest), longest, $"{nameof(longest)} must not be shorter than {nameof(shortest)} ({shortest}).");
        Shortest = shortest;
        Longest = longest;
    }

    public MinimumDiscoveryTime(TimeSpan duration) : this(duration, duration)
    {
    }

    /// <returns>A duration between <see cref="Shortest"/> and <see cref="Longest"/>, evenly distributed</returns>
    public TimeSpan PickDuration(Random random)
    {
        return Shortest == Longest ? Shortest : Shortest + (Longest - Shortest) * random.NextDouble();
    }

    public override string ToString() => Shortest == Longest ? Format(Shortest) : $"{Format(Shortest)}-{Format(Longest)}";

    /// <summary>
    /// Reads a duration like <c>1500ms</c> or <c>2s</c>, or a range of two like <c>500ms-3s</c>. Plain numbers are milliseconds.
    /// </summary>
    public static bool TryParse(string text, out MinimumDiscoveryTime time, out string error)
    {
        time = new MinimumDiscoveryTime(TimeSpan.Zero);
        var parts = text.Split('-');
        if (parts.Length > 2)
        {
            error = $"'{text}' is not a valid minimum discovery time; expected {Syntax}";
            return false;
        }
        if (!TryParseDuration(parts[0], out var shortest) || !TryParseDuration(parts[^1], out var longest))
        {
            error = $"'{text}' is not a valid minimum discovery time; expected {Syntax}";
            return false;
        }
        if (longest < shortest)
        {
            error = $"'{text}' is not a valid minimum discovery time; the second duration must not be shorter than the first";
            return false;
        }
        time = new MinimumDiscoveryTime(shortest, longest);
        error = "";
        return true;
    }

    private static bool TryParseDuration(string text, out TimeSpan duration)
    {
        text = text.Trim();
        var factor = 1.0;
        if (text.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
            text = text[..^2];
        else if (text.EndsWith('s') || text.EndsWith('S'))
        {
            text = text[..^1];
            factor = 1000.0;
        }
        var isValid = double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value);
        duration = isValid ? TimeSpan.FromMilliseconds(value * factor) : TimeSpan.Zero;
        return isValid;
    }

    private static string Format(TimeSpan duration) => $"{duration.TotalMilliseconds.ToString("0.###", CultureInfo.InvariantCulture)}ms";
}
