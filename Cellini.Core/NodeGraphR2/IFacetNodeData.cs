using Cellini.Core.Assets;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// The data an fnode carries, eg. the tags of a track. Created by the facet provider of its Facet.
/// </summary>
/// <remarks>
/// Owned by its fnode, which disposes it when the fnode is discarded or deleted, or its data is replaced.
/// So it may hold resources that go with the fnode, eg. the handle of a thumbnail asset.
/// Should not change after it was handed to the graph. A provider replaces it by rematerializing instead.
/// </remarks>
public interface IFacetNodeData : IDisposable
{
    /// <returns>A name to show for the fnode, eg. the title of a track. Not part of its path.</returns>
    string DisplayName { get; }

    /// <returns>An icon to show for the fnode, or <c>null</c> to leave the choice to the client.</returns>
    AssetRef? DisplayIcon { get; }
}
