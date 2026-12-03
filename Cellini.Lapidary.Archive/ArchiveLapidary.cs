using Cellini.Core.Assets;
using Cellini.Core.Graph;
using Cellini.Core.Hosting;
using Cellini.Core.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cellini.Lapidary.Archive;

/// <summary>
/// The Cellini module for archives: contributes the <c>archive</c> Facet of zip files, see <see cref="ArchiveFacetProvider"/>, and its icon.
/// </summary>
/// <remarks>Added by <c>CelliniRT.CreateCommonBuilder</c>. Defines the icon of the Facet on start and deletes it on stop, see <see cref="FacetIconAssets"/>.</remarks>
public sealed class ArchiveLapidary : ICelliniModule
{
    public static SymbolicIcon Icon { get; } = new("FolderZipOutline");

    public void Configure(IHostApplicationBuilder builder)
    {
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IFacetProvider, ArchiveFacetProvider>());
    }

    public Task StartAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var assetHost = services.GetRequiredService<IAssetHost>();
        _icon = assetHost.Define(AssetSource.FromData(Icon));
        if (!assetHost.TryDefineAlias(FacetIconAssets.GetAlias(ArchiveEntryData.Facet), _icon.Id, overrides: false, out _, out var error))
            services.GetRequiredService<ILogger<ArchiveLapidary>>().LogWarning("The archive Facet has no icon: {Error}", error);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _icon?.Dispose();
        _icon = null;
        return Task.CompletedTask;
    }

    private AssetHandle? _icon;
}
