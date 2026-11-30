using System.Collections.Immutable;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Part of a pin: asks the graph to discover and keep the children of the pinned node. Immutable, compared by value.
/// </summary>
/// <remarks>
/// On a cnode pin it runs a canonical listing, on an fnode pin a private listing.
/// The graph then runs materialization attempts on the children for the Facets of <see cref="Filter"/>.
/// Queries on the same path are merged, see <see cref="Merge"/>. See design/NodeGraph.md, "Expansion".
/// </remarks>
public sealed class ExpansionQuery : IEquatable<ExpansionQuery>
{
    /// <returns>The Facets the children are materialized with, and kept with.</returns>
    public FacetFilter Filter { get; }

    /// <returns>
    /// Conventions that only ever restrict, eg. <c>folders-only</c>. Every provider decides how to apply them.
    /// Mostly a hint to reduce load: clients still filter the children on facet data they understand.
    /// </returns>
    public ImmutableSortedSet<string> Restrictions { get; }

    /// <exception cref="ArgumentException">When a restriction is empty or white space.</exception>
    public ExpansionQuery(FacetFilter filter, params IEnumerable<string> restrictions)
    {
        Filter = filter;
        Restrictions = restrictions.ToImmutableSortedSet(StringComparer.Ordinal);
        foreach (var restriction in Restrictions)
        {
            if (string.IsNullOrWhiteSpace(restriction))
                throw new ArgumentException("Restrictions must not be empty.", nameof(restrictions));
        }
    }

    /// <returns>The query of two pins on the same path: the superset of their filters, and only the restrictions both share.</returns>
    public ExpansionQuery Merge(ExpansionQuery other) => new(Filter.Union(other.Filter), Restrictions.Intersect(other.Restrictions));

    public bool HasRestriction(string restriction) => Restrictions.Contains(restriction);

    public bool Equals(ExpansionQuery? other) => other is not null && Filter.Equals(other.Filter) && Restrictions.SetEquals(other.Restrictions);

    public override bool Equals(object? obj) => obj is ExpansionQuery other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Filter);
        foreach (var restriction in Restrictions)
            hash.Add(restriction);
        return hash.ToHashCode();
    }

    public override string ToString() => Restrictions.IsEmpty ? Filter.ToString() : $"{Filter} [{string.Join(", ", Restrictions)}]";
}
