using Cellini.Core.Graph;
using Cellini.Core.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Cellini.Lapidary.Archive;

/// <summary>
/// The Cellini module for archives: contributes the <c>archive</c> Facet of zip files, see <see cref="ArchiveFacetProvider"/>.
/// </summary>
/// <remarks>Added by <c>CelliniRT.CreateCommonBuilder</c>. Needs nothing on start or stop.</remarks>
public sealed class ArchiveLapidary : ICelliniModule
{
    public void Configure(IHostApplicationBuilder builder)
    {
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IFacetProvider, ArchiveFacetProvider>());
    }
}
