namespace Cellini.Core.Assets;

/// <summary>
/// Returns new data of an asset for every fetch, eg. a stream of a file's content. See design/AssetServer.md.
/// </summary>
/// <remarks>
/// A returned stream is owned by the fetcher, who disposes it. May be called concurrently. Disposed by the AssetServer once its asset is deleted.
/// </remarks>
public interface IAssetProxy : IDisposable
{
    /// <returns>The asset data for this fetch, eg. a <see cref="Stream"/></returns>
    /// <exception cref="Exception">When no data can be returned; the fetch then fails, while the asset still exists.</exception>
    ValueTask<object> FetchAsync(CancellationToken cancellationToken);
}
