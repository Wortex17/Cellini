using Microsoft.Extensions.Hosting;

namespace Cellini.Core.Hosting;

/// <summary>
/// A module of a Cellini runtime, eg. a Lapidary like <c>ArchiveLapidary</c>. Added with <see cref="CelliniHostBuilder.AddRuntimeModule{TModule}"/>,
/// which creates it, one instance per runtime. See design/Modules.md.
/// </summary>
/// <remarks>
/// A module contributes by adding services in <see cref="Configure"/>, eg. an <c>IFacetProvider</c>.
/// Most modules only need <see cref="Configure"/>. A module that fails to configure or start fails the launch.
/// Modules cannot be unloaded for now. Keep what a module contributes disposable, so that stays possible.
/// </remarks>
public interface ICelliniModule
{
    /// <summary>
    /// Called once while the builder is set up, before the container exists, eg. to add the module's services.
    /// </summary>
    /// <remarks>Synchronous, so every registration is done before the host is built.</remarks>
    void Configure(IHostApplicationBuilder builder);

    /// <summary>
    /// Called once after the host is built and started, in the order the modules were added, eg. to define assets.
    /// </summary>
    /// <remarks>Does nothing by default.</remarks>
    Task StartAsync(IServiceProvider services, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Called once when the runtime shuts down, in reverse order, eg. to release what <see cref="StartAsync"/> took.
    /// </summary>
    /// <remarks>Does nothing by default. Services that clean up after themselves need no stop.</remarks>
    Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
