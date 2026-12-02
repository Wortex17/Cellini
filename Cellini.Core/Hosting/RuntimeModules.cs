using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Hosting;

/// <summary>
/// Keeps the modules of the runtime, and starts and stops them with the host.
/// </summary>
/// <remarks>
/// Starts the modules in the order they were added and stops them in reverse. A module that fails to start fails the start of the host.
/// A module that fails to stop is logged, so the others are still stopped.
/// </remarks>
internal sealed class RuntimeModules(IReadOnlyList<ICelliniModule> modules, IServiceProvider services, ILogger<RuntimeModules> logger) : IRuntimeModules, IHostedService
{
    public IReadOnlyList<ICelliniModule> Modules { get; } = modules;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var module in Modules)
        {
            var name = module.GetType().Name;
            try
            {
                logger.LogDebug("Starting the module {ModuleName}", name);
                await module.StartAsync(services, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogCritical(exception, "The module {ModuleName} failed to start, so the runtime cannot start", name);
                throw;
            }
        }
        logger.LogInformation("Started {ModuleCount} modules: {ModuleNames}", Modules.Count, Modules.Select(module => module.GetType().Name));
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        for (var index = Modules.Count - 1; index >= 0; index--)
        {
            var name = Modules[index].GetType().Name;
            try
            {
                logger.LogDebug("Stopping the module {ModuleName}", name);
                await Modules[index].StopAsync(cancellationToken);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "The module {ModuleName} failed to stop, going on with the others", name);
            }
        }
    }
}
