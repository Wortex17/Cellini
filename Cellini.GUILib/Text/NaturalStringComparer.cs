using System.Globalization;

namespace Cellini.GUILib.Text;

/// <summary>
/// Compares strings like Explorer sorts names: runs of digits by their numeric value, the rest ignoring case.
/// Eg. <c>file2</c> before <c>file10</c>.
/// </summary>
/// <remarks>
/// Text runs compare with the current culture. Numbers equal in value compare by their leading zeros (fewer first),
/// strings equal apart from case compare ordinally, so the order is total.
/// </remarks>
public sealed class NaturalStringComparer : IComparer<string?>
{
    public static NaturalStringComparer Instance { get; } = new();

    public int Compare(string? first, string? second)
    {
        if (ReferenceEquals(first, second))
            return 0;
        if (first is null)
            return -1;
        if (second is null)
            return 1;

        var firstIndex = 0;
        var secondIndex = 0;
        var leadingZerosDifference = 0;
        while (firstIndex < first.Length && secondIndex < second.Length)
        {
            var firstIsDigit = char.IsAsciiDigit(first[firstIndex]);
            var secondIsDigit = char.IsAsciiDigit(second[secondIndex]);
            var firstRun = ReadRun(first, ref firstIndex, firstIsDigit);
            var secondRun = ReadRun(second, ref secondIndex, secondIsDigit);

            int result;
            if (firstIsDigit && secondIsDigit)
            {
                result = CompareNumbers(firstRun, secondRun, out var zerosDifference);
                if (leadingZerosDifference == 0)
                    leadingZerosDifference = zerosDifference;
            }
            else
            {
                result = string.Compare(firstRun.ToString(), secondRun.ToString(), CultureInfo.CurrentCulture, CompareOptions.IgnoreCase);
            }
            if (result != 0)
                return result;
        }

        // The shorter one is a prefix of the other in natural terms
        var remainderDifference = (first.Length - firstIndex).CompareTo(second.Length - secondIndex);
        if (remainderDifference != 0)
            return remainderDifference;
        if (leadingZerosDifference != 0)
            return leadingZerosDifference;
        return string.CompareOrdinal(first, second);
    }

    private static ReadOnlySpan<char> ReadRun(string text, ref int index, bool isDigitRun)
    {
        var start = index;
        while (index < text.Length && char.IsAsciiDigit(text[index]) == isDigitRun)
            index++;
        return text.AsSpan(start, index - start);
    }

    /// <param name="leadingZerosDifference">Fewer leading zeros first, eg. <c>1</c> before <c>01</c>, for numbers of equal value</param>
    private static int CompareNumbers(ReadOnlySpan<char> first, ReadOnlySpan<char> second, out int leadingZerosDifference)
    {
        var firstDigits = first.TrimStart('0');
        var secondDigits = second.TrimStart('0');
        leadingZerosDifference = (first.Length - firstDigits.Length).CompareTo(second.Length - secondDigits.Length);

        // Without leading zeros, more digits means a larger number; equally long numbers compare digit by digit
        var lengthDifference = firstDigits.Length.CompareTo(secondDigits.Length);
        return lengthDifference != 0 ? lengthDifference : firstDigits.SequenceCompareTo(secondDigits);
    }
}
