using Cellini.Core.Assets;
using Cellini.Core.Imaging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Graph.FileSystem;

/// <summary>
/// Defines the icon of the <c>fs</c> Facet when the runtime starts, and deletes it when it stops, as a module would. See <see cref="FacetIconAssets"/>.
/// </summary>
internal sealed class FsFacetIcon(IAssetHost assetHost, ILogger<FsFacetIcon> logger) : IHostedService
{
    public static SymbolicIcon Icon { get; } = new("FolderOutline");

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _asset = assetHost.Define(AssetSource.FromData(Icon));
        if (!assetHost.TryDefineAlias(FacetIconAssets.GetAlias(FsFacetData.Facet), _asset.Id, overrides: false, out _, out var error))
            logger.LogWarning("The fs Facet has no icon: {Error}", error);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _asset?.Dispose();
        _asset = null;
        return Task.CompletedTask;
    }

    private AssetHandle? _asset;
}
