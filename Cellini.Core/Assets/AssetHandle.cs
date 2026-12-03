namespace Cellini.Core.Assets;

/// <summary>
/// The temporary handle of an asset defined through <see cref="IAssetHost.Define"/>. Disposing it deletes the asset with its aliases.
/// </summary>
/// <remarks>
/// Becomes invalid once the asset is deleted otherwise, eg. by its GUID. Disposing an invalid handle does nothing. Thread safe.
/// </remarks>
public sealed class AssetHandle : IDisposable
{
    public Guid Id { get; }

    /// <returns>A reference to the asset by its GUID, eg. to hand to clients</returns>
    public AssetRef Ref => AssetRef.FromId(Id);

    /// <returns>Whether the asset still exists, ie. disposing the handle would delete it</returns>
    public bool IsValid => _isValid();

    internal AssetHandle(Guid id, Func<bool> isValid, Action delete)
    {
        Id = id;
        _isValid = isValid;
        _delete = delete;
    }

    public void Dispose() => _delete();

    private readonly Func<bool> _isValid;
    private readonly Action _delete;
}

/// <summary>
/// The handle of an alias defined through <see cref="IAssetHost.TryDefineAlias"/>. Disposing it removes the alias, not the asset.
/// </summary>
/// <remarks>
/// Becomes invalid once the alias points elsewhere, ie. was defined again with the override flag, or its asset was deleted. Disposing an invalid handle does nothing.
/// To keep an alias as long as its asset, never dispose its handle. Thread safe.
/// </remarks>
public sealed class AssetAliasHandle : IDisposable
{
    public string Alias { get; }

    /// <returns>The GUID of the asset the alias points to</returns>
    public Guid Id { get; }

    /// <returns>A reference to the asset by the alias, eg. to hand to clients</returns>
    public AssetRef Ref => AssetRef.FromAlias(Alias);

    /// <returns>Whether the alias still points to <see cref="Id"/> for this handle, ie. disposing the handle would remove it</returns>
    public bool IsValid => _isValid();

    internal AssetAliasHandle(string alias, Guid id, Func<bool> isValid, Action remove)
    {
        Alias = alias;
        Id = id;
        _isValid = isValid;
        _remove = remove;
    }

    public void Dispose() => _remove();

    private readonly Func<bool> _isValid;
    private readonly Action _remove;
}
