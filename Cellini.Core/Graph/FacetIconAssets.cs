using Cellini.Core.Assets;

namespace Cellini.Core.Graph;

/// <summary>
/// Where the icon of a Facet is: an asset under the alias <c>{facet}/icon</c>, defined by the module of the Facet when it starts. See design/AssetServer.md, "Facet icons".
/// </summary>
public static class FacetIconAssets
{
    /// <returns>The alias of the icon of <paramref name="facet"/>, eg. <c>archive/icon</c></returns>
    public static string GetAlias(string facet) => facet + "/icon";

    /// <returns>A reference to the icon of <paramref name="facet"/>, eg. for <see cref="IFacetProvider.FacetIcons"/></returns>
    public static AssetRef GetRef(string facet) => AssetRef.FromAlias(GetAlias(facet));
}
