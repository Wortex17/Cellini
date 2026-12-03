using System.Diagnostics.CodeAnalysis;

namespace Cellini.Core.Assets;

public enum AssetFetchStatus
{
    /// <summary>The asset exists and its data was fetched.</summary>
    Found,
    /// <summary>No asset has the GUID, or no asset has the alias.</summary>
    NotFound,
    /// <summary>The asset exists, but its loader or proxy failed, see <see cref="AssetFetchResult.Error"/>.</summary>
    Failed,
}

/// <summary>
/// What <see cref="IAssetProvider.FetchAsync"/> found. Carries no media type: the .NET type of <see cref="Data"/> says what it is.
/// </summary>
/// <param name="Id">The GUID of the asset; <c>null</c> if not found</param>
/// <param name="Data">The data if found, eg. an <see cref="Imaging.EncodedImage"/> or a <see cref="Stream"/>; else <c>null</c></param>
/// <param name="Error">Why the loader or proxy failed; else <c>null</c></param>
public sealed record AssetFetchResult(AssetFetchStatus Status, Guid? Id, object? Data, Exception? Error)
{
    public static AssetFetchResult NotFound { get; } = new(AssetFetchStatus.NotFound, null, null, null);

    /// <returns>Whether the asset exists, ie. was found or failed to load</returns>
    public bool Exists => Status != AssetFetchStatus.NotFound;

    /// <returns>Whether the asset was found and its data is a <typeparamref name="T"/></returns>
    public bool TryGetDataAs<T>([NotNullWhen(true)] out T? data)
    {
        if (Status == AssetFetchStatus.Found && Data is T typed)
        {
            data = typed;
            return true;
        }
        data = default;
        return false;
    }
}
