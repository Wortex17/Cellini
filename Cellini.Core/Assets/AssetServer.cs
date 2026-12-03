using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Assets;

/// <summary>
/// The default AssetServer: keeps defined assets and aliases in memory, and serves them by GUID or alias. See design/AssetServer.md.
/// </summary>
/// <remarks>
/// Handles hold the registration they were given. They only act while the server still holds that same registration, so a handle of a deleted asset
/// or of an alias defined again never removes what came after it.
/// Loaders and proxies run outside the lock. A fetch that started before its asset was deleted may still run its loader, which is disposed meanwhile.
/// Disposing the server deletes every asset, eg. when the host shuts down.
/// </remarks>
public sealed class AssetServer : IAssetHost, IAssetProvider, IDisposable
{
    public AssetServer(ILogger<AssetServer> logger)
    {
        _logger = logger;
    }

    public AssetHandle Define(AssetSource source)
    {
        var asset = Add(source, isPermanent: false);
        return new AssetHandle(asset.Id, () => IsCurrent(asset), () => Delete(asset));
    }

    public Guid DefinePermanent(AssetSource source) => Add(source, isPermanent: true).Id;

    public bool Delete(Guid id)
    {
        AssetEntry? asset;
        lock (_lock)
            asset = _assets.GetValueOrDefault(id);
        return asset is not null && Delete(asset);
    }

    public bool TryDefineAlias(string alias, Guid id, bool overrides, [NotNullWhen(true)] out AssetAliasHandle? handle, [NotNullWhen(false)] out string? error)
    {
        if (string.IsNullOrEmpty(alias) || alias.Trim() != alias)
            throw new ArgumentException($"'{alias}' is no valid asset alias. Aliases are non-empty and have no leading or trailing white space, eg. archive/icon.", nameof(alias));
        handle = null;
        AliasEntry entry;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (!_assets.TryGetValue(id, out var asset))
            {
                error = $"The alias {alias} cannot point to the asset {id}, as no asset has that GUID.";
                _logger.LogWarning("Could not define the asset alias {Alias}: no asset has the GUID {AssetId}", alias, id);
                return false;
            }
            if (_aliases.TryGetValue(alias, out var existing))
            {
                if (!overrides)
                {
                    error = $"The alias {alias} points to the asset {existing.Asset.Id} already. Pass overrides to point it to {id} instead.";
                    _logger.LogWarning("Could not define the asset alias {Alias} for {AssetId}: it points to {ExistingAssetId} already", alias, id, existing.Asset.Id);
                    return false;
                }
                existing.Asset.Aliases.Remove(existing);
                _logger.LogDebug("Overriding the asset alias {Alias}, which pointed to {ExistingAssetId}", alias, existing.Asset.Id);
            }
            entry = new AliasEntry(alias, asset);
            _aliases[alias] = entry;
            asset.Aliases.Add(entry);
        }
        _logger.LogDebug("Defined the asset alias {Alias} for {AssetId}", alias, id);
        handle = new AssetAliasHandle(alias, id, () => IsCurrent(entry), () => Remove(entry));
        error = null;
        return true;
    }

    public bool Contains(AssetRef reference)
    {
        lock (_lock)
            return Find(reference) is not null;
    }

    public async ValueTask<AssetFetchResult> FetchAsync(AssetRef reference, CancellationToken cancellationToken = default)
    {
        AssetEntry? asset;
        lock (_lock)
            asset = Find(reference);
        if (asset is null)
        {
            _logger.LogTrace("No asset {AssetRef} to fetch", reference);
            return AssetFetchResult.NotFound;
        }

        var source = asset.Source;
        if (source.Kind == AssetSourceKind.Data)
            return new AssetFetchResult(AssetFetchStatus.Found, asset.Id, source.Data, null);
        try
        {
            var data = source.Kind == AssetSourceKind.Loader
                ? await source.Loader!.LoadAsync(cancellationToken).ConfigureAwait(false)
                : await source.Proxy!.FetchAsync(cancellationToken).ConfigureAwait(false);
            return new AssetFetchResult(AssetFetchStatus.Found, asset.Id, data, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // The asset exists, so this is a failure, not "not found"
            _logger.LogWarning(exception, "The {SourceKind} of the asset {AssetRef} ({AssetId}) failed", source.Kind, reference, asset.Id);
            return new AssetFetchResult(AssetFetchStatus.Failed, asset.Id, null, exception);
        }
    }

    /// <summary>
    /// Deletes every asset and disposes their loaders and proxies
    /// </summary>
    public void Dispose()
    {
        List<AssetEntry> assets;
        lock (_lock)
        {
            if (_isDisposed)
                return;
            _isDisposed = true;
            assets = [.. _assets.Values];
            _assets.Clear();
            _aliases.Clear();
        }
        _logger.LogDebug("Shutting down, deleting {AssetCount} assets", assets.Count);
        foreach (var asset in assets)
            DisposeSource(asset);
    }

    private AssetEntry Add(AssetSource source, bool isPermanent)
    {
        ArgumentNullException.ThrowIfNull(source);
        var asset = new AssetEntry(Guid.NewGuid(), source);
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            _assets.Add(asset.Id, asset);
        }
        _logger.LogDebug("Defined the {Lifetime} asset {AssetId} from {SourceKind}", isPermanent ? "permanent" : "temporary", asset.Id, source.Kind);
        return asset;
    }

    /// <remarks>Must be called under the lock.</remarks>
    private AssetEntry? Find(AssetRef reference)
    {
        if (reference.Id is { } id)
            return _assets.GetValueOrDefault(id);
        return _aliases.GetValueOrDefault(reference.Alias!)?.Asset;
    }

    private bool IsCurrent(AssetEntry asset)
    {
        lock (_lock)
            return _assets.GetValueOrDefault(asset.Id) == asset;
    }

    private bool IsCurrent(AliasEntry alias)
    {
        lock (_lock)
            return _aliases.GetValueOrDefault(alias.Alias) == alias;
    }

    private bool Delete(AssetEntry asset)
    {
        lock (_lock)
        {
            if (_assets.GetValueOrDefault(asset.Id) != asset)
                return false;
            _assets.Remove(asset.Id);
            foreach (var alias in asset.Aliases)
                _aliases.Remove(alias.Alias);
        }
        _logger.LogDebug("Deleted the asset {AssetId} with {AliasCount} aliases", asset.Id, asset.Aliases.Count);
        DisposeSource(asset);
        return true;
    }

    private void Remove(AliasEntry alias)
    {
        lock (_lock)
        {
            if (_aliases.GetValueOrDefault(alias.Alias) != alias)
                return;
            _aliases.Remove(alias.Alias);
            alias.Asset.Aliases.Remove(alias);
        }
        _logger.LogDebug("Removed the asset alias {Alias} of {AssetId}", alias.Alias, alias.Asset.Id);
    }

    private void DisposeSource(AssetEntry asset)
    {
        try
        {
            asset.Source.Loader?.Dispose();
            asset.Source.Proxy?.Dispose();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Disposing the {SourceKind} of the asset {AssetId} failed", asset.Source.Kind, asset.Id);
        }
    }

    private readonly ILogger<AssetServer> _logger;
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, AssetEntry> _assets = [];
    private readonly Dictionary<string, AliasEntry> _aliases = new(StringComparer.Ordinal);
    private bool _isDisposed;

    // Classes, not records, as handles must compare registrations by identity: an alias defined again for the same asset is a new registration
    private sealed class AssetEntry(Guid id, AssetSource source)
    {
        public Guid Id { get; } = id;

        public AssetSource Source { get; } = source;

        /// <returns>The aliases pointing to the asset; changed under the lock</returns>
        public List<AliasEntry> Aliases { get; } = [];
    }

    private sealed class AliasEntry(string alias, AssetEntry asset)
    {
        public string Alias { get; } = alias;

        public AssetEntry Asset { get; } = asset;
    }
}
