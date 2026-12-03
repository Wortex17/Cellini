namespace Cellini.Core.Assets;

/// <summary>
/// Loads the data of an asset when it is fetched, eg. the thumbnail of a video. See design/AssetServer.md.
/// </summary>
/// <remarks>
/// Whether and how long it caches the data is up to the implementation; the AssetServer calls <see cref="LoadAsync"/> on every fetch.
/// May be called concurrently. Disposed by the AssetServer once its asset is deleted.
/// </remarks>
public interface IAssetLoader : IDisposable
{
    /// <returns>The asset data, eg. an <see cref="Imaging.EncodedImage"/></returns>
    /// <exception cref="Exception">When the data cannot be loaded; the fetch then fails, while the asset still exists.</exception>
    ValueTask<object> LoadAsync(CancellationToken cancellationToken);
}
