using System.Collections.Immutable;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// The children a listing found, with the immediate Facets that came along. Immutable once complete.
/// </summary>
/// <remarks>
/// Made to accept an incoming stream later, and to be returned before the stream ends. For now it is only created complete.
/// The graph takes over the facet data of the immediate Facets, and disposes what it does not use.
/// See design/NodeGraph.md, "Keeping provider load low".
/// </remarks>
public sealed class CNodeList
{
    public static CNodeList Empty { get; } = new([]);

    /// <returns>The children found so far. All of them once <see cref="IsComplete"/>.</returns>
    public ImmutableArray<CNodeListEntry> Entries { get; }

    /// <returns>Whether the listing has ended. Always <c>true</c> until listings stream.</returns>
    public bool IsComplete => true;

    private CNodeList(ImmutableArray<CNodeListEntry> entries)
    {
        Entries = entries;
    }

    /// <returns>A complete list of <paramref name="entries"/>.</returns>
    /// <exception cref="ArgumentException">When two entries have the same name.</exception>
    public static CNodeList Create(params IEnumerable<CNodeListEntry> entries)
    {
        var array = entries.ToImmutableArray();
        var duplicate = array.GroupBy(entry => entry.Name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new ArgumentException($"The listing has the name '{duplicate.Key}' twice. Every child is listed once.", nameof(entries));
        return array.IsEmpty ? Empty : new CNodeList(array);
    }
}

/// <summary>
/// One child of a <see cref="CNodeList"/>.
/// </summary>
/// <param name="Name">The name of the child step, eg. <c>01.mp3</c>. The child is a cnode, also in a private listing.</param>
/// <param name="ImmediateFacets">The fnodes the listing delivers along with the child, eg. its <c>fs</c> Facet. Only Facets in the filter of the query.</param>
public sealed record CNodeListEntry(string Name, ImmutableArray<ImmediateFacet> ImmediateFacets)
{
    public CNodeListEntry(string name, params IEnumerable<ImmediateFacet> immediateFacets) : this(name, immediateFacets.ToImmutableArray())
    {
    }
}

/// <summary>
/// An fnode a listing delivers along with a child, so its provider is not asked again.
/// </summary>
/// <param name="Error">Why the data is incomplete, as with <see cref="MaterializationAttemptResult.Success"/>.</param>
/// <param name="References">The references of the fnode, as with <see cref="MaterializationAttemptResult.Success"/>.</param>
public sealed record ImmediateFacet(string Facet, IFacetNodeData Data, NodeError? Error = null, ImmutableArray<NodeReference> References = default)
{
    public ImmutableArray<NodeReference> References { get; init; } = References.IsDefault ? [] : References;
}
