using System.Collections.Immutable;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Which Facets a request is about: any, none, or a set of facet identifiers. Immutable, compared by value.
/// </summary>
/// <remarks>
/// Used by materializing, pins and expansions, see design/NodeGraph.md.
/// </remarks>
public sealed class FacetFilter : IEquatable<FacetFilter>
{
    public static FacetFilter Any { get; } = new(isAny: true, []);

    public static FacetFilter None { get; } = new(isAny: false, []);

    public bool IsAny { get; }

    public bool IsNone => !IsAny && Facets.IsEmpty;

    /// <returns>The facet identifiers of a set filter, empty for <see cref="Any"/> and <see cref="None"/>.</returns>
    public ImmutableSortedSet<string> Facets { get; }

    private FacetFilter(bool isAny, ImmutableSortedSet<string> facets)
    {
        IsAny = isAny;
        Facets = facets;
    }

    /// <exception cref="ArgumentException">When a facet is no valid facet identifier, see <see cref="NodePath.IsValidFacetId"/>.</exception>
    public static FacetFilter Of(params IEnumerable<string> facets)
    {
        var set = facets.ToImmutableSortedSet(StringComparer.Ordinal);
        foreach (var facet in set)
        {
            if (!NodePath.IsValidFacetId(facet) || facet == NodePath.NodeContext)
                throw new ArgumentException($"'{facet}' is not a valid facet identifier for a filter. Use only [a-z0-9._-], and not '{NodePath.NodeContext}'.", nameof(facets));
        }
        return set.IsEmpty ? None : new FacetFilter(isAny: false, set);
    }

    public bool Contains(string facet) => IsAny || Facets.Contains(facet);

    /// <returns>The facets of this filter among <paramref name="availableFacets"/>, eg. all of them for <see cref="Any"/>.</returns>
    public IEnumerable<string> SelectFrom(IEnumerable<string> availableFacets) => availableFacets.Where(Contains);

    /// <returns>The superset of both filters, as for merging pins and expansions.</returns>
    public FacetFilter Union(FacetFilter other)
    {
        if (IsAny || other.IsAny)
            return Any;
        return Of(Facets.Union(other.Facets));
    }

    public bool Equals(FacetFilter? other) => other is not null && IsAny == other.IsAny && Facets.SetEquals(other.Facets);

    public override bool Equals(object? obj) => obj is FacetFilter other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(IsAny);
        foreach (var facet in Facets)
            hash.Add(facet);
        return hash.ToHashCode();
    }

    public override string ToString() => IsAny ? "any" : IsNone ? "none" : "{" + string.Join(", ", Facets) + "}";
}
