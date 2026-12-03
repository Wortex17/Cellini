namespace Cellini.Core.Assets;

public enum AssetSourceKind
{
    /// <summary>The data is held by the AssetServer, eg. a static icon.</summary>
    Data,
    /// <summary>An <see cref="IAssetLoader"/> loads the data when fetched, and may cache it.</summary>
    Loader,
    /// <summary>An <see cref="IAssetProxy"/> returns new data for every fetch, eg. a stream.</summary>
    Proxy,
}

/// <summary>
/// Where the data of an asset comes from, given to <see cref="IAssetHost"/> when defining it. See design/AssetServer.md.
/// </summary>
/// <remarks>
/// Loaders and proxies are owned by the AssetServer once defined, which disposes them with their asset. Data is never disposed, as it may be shared.
/// </remarks>
public sealed class AssetSource
{
    public AssetSourceKind Kind { get; }

    /// <returns>The data of a <see cref="AssetSourceKind.Data"/> source, else <c>null</c></returns>
    public object? Data { get; }

    /// <returns>The loader of a <see cref="AssetSourceKind.Loader"/> source, else <c>null</c></returns>
    public IAssetLoader? Loader { get; }

    /// <returns>The proxy of a <see cref="AssetSourceKind.Proxy"/> source, else <c>null</c></returns>
    public IAssetProxy? Proxy { get; }

    /// <param name="data">Any object, eg. a decoded bitmap or an <see cref="Imaging.EncodedImage"/></param>
    public static AssetSource FromData(object data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new AssetSource(AssetSourceKind.Data, data, null, null);
    }

    public static AssetSource FromLoader(IAssetLoader loader)
    {
        ArgumentNullException.ThrowIfNull(loader);
        return new AssetSource(AssetSourceKind.Loader, null, loader, null);
    }

    public static AssetSource FromProxy(IAssetProxy proxy)
    {
        ArgumentNullException.ThrowIfNull(proxy);
        return new AssetSource(AssetSourceKind.Proxy, null, null, proxy);
    }

    private AssetSource(AssetSourceKind kind, object? data, IAssetLoader? loader, IAssetProxy? proxy)
    {
        Kind = kind;
        Data = data;
        Loader = loader;
        Proxy = proxy;
    }
}
