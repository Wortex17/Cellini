using System.Collections.Frozen;
using Cellini.Core.Assets;

namespace Cellini.Core.Graph;

/// <summary>
/// <see cref="IFacetProviderLocator"/> over a fixed set of providers, eg. those registered as services.
/// </summary>
public sealed class FacetProviderLocator : IFacetProviderLocator
{
    public IReadOnlyCollection<string> Facets => _providersByFacet.Keys;

    public IReadOnlyCollection<string> PrivateTreeFacets { get; }

    /// <exception cref="ArgumentException">When two providers claim the same Facet. What should happen then is not decided yet, see design/Modules.md.</exception>
    /// <exception cref="ArgumentException">When a provider claims the reserved <see cref="NodePath.NodeContext"/> or an invalid facet identifier.</exception>
    /// <exception cref="ArgumentException">When a provider declares a private tree or an icon for a Facet it does not provide.</exception>
    public FacetProviderLocator(IEnumerable<IFacetProvider> providers)
    {
        var providersByFacet = new Dictionary<string, IFacetProvider>(StringComparer.Ordinal);
        var icons = new Dictionary<string, AssetRef>(StringComparer.Ordinal);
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
            var undeclared = provider.PrivateTreeFacets.FirstOrDefault(facet => !provider.Facets.Contains(facet));
            if (undeclared is not null)
                throw new ArgumentException($"{provider.GetType().Name} declares a private tree for '{undeclared}', which is not one of its Facets. Add it to {nameof(IFacetProvider.Facets)}.", nameof(providers));
            foreach (var (facet, icon) in provider.FacetIcons)
            {
                if (!provider.Facets.Contains(facet))
                    throw new ArgumentException($"{provider.GetType().Name} declares an icon for '{facet}', which is not one of its Facets. Add it to {nameof(IFacetProvider.Facets)}.", nameof(providers));
                icons.Add(facet, icon);
            }
        }
        _providersByFacet = providersByFacet.ToFrozenDictionary(StringComparer.Ordinal);
        PrivateTreeFacets = [.. providersByFacet.Values.Distinct().SelectMany(provider => provider.PrivateTreeFacets).Order(StringComparer.Ordinal)];
        _icons = icons.ToFrozenDictionary(StringComparer.Ordinal);
    }

    public IFacetProvider? GetProvider(string facet) => _providersByFacet.GetValueOrDefault(facet);

    public AssetRef? GetFacetIcon(string facet) => _icons.GetValueOrDefault(facet);

    private readonly FrozenDictionary<string, IFacetProvider> _providersByFacet;
    private readonly FrozenDictionary<string, AssetRef> _icons;
}
