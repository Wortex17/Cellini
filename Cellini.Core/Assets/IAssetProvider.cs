namespace Cellini.Core.Assets;

/// <summary>
/// Fetches assets by GUID or alias, for modules that read assets, eg. a client. Implemented by the AssetServer. See design/AssetServer.md.
/// </summary>
/// <remarks>Thread safe.</remarks>
public interface IAssetProvider
{
    /// <returns>Whether the asset is defined, or the alias points to one. Runs no loader.</returns>
    bool Contains(AssetRef reference);

    /// <summary>
    /// Fetches the data of the asset: its data, what its loader loads, or what its proxy returns for this fetch
    /// </summary>
    /// <remarks>A fetched stream is owned by the caller, who disposes it.</remarks>
    /// <exception cref="OperationCanceledException">When <paramref name="cancellationToken"/> is cancelled.</exception>
    ValueTask<AssetFetchResult> FetchAsync(AssetRef reference, CancellationToken cancellationToken = default);
}
