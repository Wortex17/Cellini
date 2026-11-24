using Cellini.Core.Paths;

namespace Cellini.Core.Browsing;

/// <summary>
/// The history of a <see cref="IFacetBrowser"/>: its location with the back and forward entries around it, eg. to copy it to a new window.
/// </summary>
/// <param name="Back">The entries <see cref="IFacetBrowser.GoBackAsync"/> goes to, the nearest first</param>
/// <param name="Current">The location</param>
/// <param name="Forward">The entries <see cref="IFacetBrowser.GoForwardAsync"/> goes to, the nearest first</param>
public sealed record NavigationHistory(IReadOnlyList<NodePath> Back, NodePath Current, IReadOnlyList<NodePath> Forward)
{
    /// <returns>The history after going back <paramref name="steps"/> entries, ie. the skipped entries and the location are forward entries then</returns>
    /// <exception cref="ArgumentOutOfRangeException">When <paramref name="steps"/> is less than 1 or more than <see cref="Back"/> holds</exception>
    public NavigationHistory MoveBack(int steps)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(steps, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(steps, Back.Count);
        // The skipped entries come back in reverse, the nearest to the new location first
        var forward = Back.Take(steps - 1).Reverse().Append(Current).Concat(Forward).ToList();
        return new NavigationHistory(Back.Skip(steps).ToList(), Back[steps - 1], forward);
    }

    /// <returns>The history after going forward <paramref name="steps"/> entries, ie. the location and the skipped entries are back entries then</returns>
    /// <exception cref="ArgumentOutOfRangeException">When <paramref name="steps"/> is less than 1 or more than <see cref="Forward"/> holds</exception>
    public NavigationHistory MoveForward(int steps)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(steps, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(steps, Forward.Count);
        var back = Forward.Take(steps - 1).Reverse().Append(Current).Concat(Back).ToList();
        return new NavigationHistory(back, Forward[steps - 1], Forward.Skip(steps).ToList());
    }
}
