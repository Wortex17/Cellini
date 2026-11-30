using System.Collections.Frozen;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// <see cref="IFacetProviderLocator"/> over a fixed set of providers, eg. those registered as services.
/// </summary>
public sealed class FacetProviderLocator : IFacetProviderLocator
{
    public IReadOnlyCollection<string> Facets => _providersByFacet.Keys;

    /// <exception cref="ArgumentException">When two providers claim the same Facet. What should happen then is not decided yet, see design/Modules.md.</exception>
    /// <exception cref="ArgumentException">When a provider claims the reserved <see cref="NodePath.NodeContext"/> or an invalid facet identifier.</exception>
    public FacetProviderLocator(IEnumerable<IFacetProvider> providers)
    {
        var providersByFacet = new Dictionary<string, IFacetProvider>(StringComparer.Ordinal);
        foreach (var provider in providers)
        {
            foreach (var facet in provider.Facets)
            {
                if (!NodePath.IsValidFacetId(facet) || facet == NodePath.NodeContext)
                    throw new ArgumentException($"{provider.GetType().Name} claims '{facet}', which is no valid facet identifier for a provider.", nameof(providers));
                if (providersByFacet.TryGetValue(facet, out var other))
                    throw new ArgumentException($"Both {other.GetType().Name} and {provider.GetType().Name} claim the Facet '{facet}'. Register only one of them.", nameof(providers));
                providersByFacet.Add(facet, provider);
            }
        }
        _providersByFacet = providersByFacet.ToFrozenDictionary(StringComparer.Ordinal);
    }

    public IFacetProvider? GetProvider(string facet) => _providersByFacet.GetValueOrDefault(facet);

    private readonly FrozenDictionary<string, IFacetProvider> _providersByFacet;
}
