using Cellini.Core.Assets;

namespace Cellini.Core.Graph;

/// <summary>
/// Finds the facet provider of a Facet. The node graph asks it, never the DI container.
/// </summary>
/// <remarks>
/// Kept apart from the container, so it can later also take providers that come and go at runtime. See design/Modules.md, "Contributions".
/// </remarks>
public interface IFacetProviderLocator
{
    /// <returns>The facet identifiers of all known providers.</returns>
    IReadOnlyCollection<string> Facets { get; }

    /// <returns>The Facets whose fnodes may have private trees, see <see cref="IFacetProvider.PrivateTreeFacets"/>.</returns>
    IReadOnlyCollection<string> PrivateTreeFacets { get; }

    /// <returns>The icon of <paramref name="facet"/>, see <see cref="IFacetProvider.FacetIcons"/>; <c>null</c> if it has none</returns>
    AssetRef? GetFacetIcon(string facet);

    /// <returns>The provider of <paramref name="facet"/>, or <c>null</c> if there is none.</returns>
    IFacetProvider? GetProvider(string facet);
}
