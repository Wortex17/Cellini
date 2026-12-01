using Cellini.Core.Actions;
using Cellini.Core.Desktop;
using Cellini.Core.NodeGraphR2;
using Cellini.Core.NodeGraphR2.FileSystem;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging;

namespace Cellini.RT;

/// <summary>
/// The client independent objects of a Cellini process: the VFS, the root provider, the node store, the node graph with its providers, the desktop shell and the action resolver.
/// Creates and owns them, and disposes them as one.
/// </summary>
/// <remarks>
/// One instance per process in the app, shared by all its windows. Tests and perf checks create one per case.
/// Disposes in reverse order of creation, so the store stops observing before the providers end their watches, and those before the VFS stops its watchers.
/// </remarks>
public sealed class CoreServices : IDisposable
{
    /// <returns>The VFS shared by every component that needs file data</returns>
    public IVirtualFileSystem VirtualFileSystem { get; }

    /// <returns>The provider owning the root of <see cref="Store"/>, possibly wrapped by development aids</returns>
    public INodeRootProvider RootProvider { get; }

    /// <returns>The node store shared by all visitors. Owned by these services, so visitors never dispose it.</returns>
    public INodeStore Store { get; }

    /// <returns>
    /// The node graph, by default over the VFS backed cnode provider with <c>fs</c>. Owned by these services, so browsers never dispose it.
    /// Browsed by the clients. Exists next to <see cref="Store"/> until the old model is removed, see design/Refactoring.md, step 5.
    /// </returns>
    public INodeGraph NodeGraph { get; }

    /// <returns>Looks up the actual casing of paths users enter, before browsers navigate to them</returns>
    public INodePathCasingResolver PathCasingResolver { get; }

    /// <returns>The shell that opens and reveals files, <c>null</c> if there is none</returns>
    public IDesktopShell? DesktopShell { get; }

    public INodeActionResolver ActionResolver { get; }

    /// <summary>
    /// Creates everything with the defaults of the desktop app, ie. the real file system and the shell of the running platform
    /// </summary>
    public CoreServices(ILoggerFactory loggerFactory) : this(new CoreServicesOptions(), loggerFactory)
    {
    }

    /// <param name="loggerFactory">Creates the loggers of everything created here. Should outlive these services, so their disposal is logged.</param>
    public CoreServices(CoreServicesOptions options, ILoggerFactory loggerFactory)
    {
        _logger = loggerFactory.CreateLogger<CoreServices>();
        try
        {
            // One VFS for the whole process, so every component shares its listings and watchers
            var virtualFileSystem = new VirtualFileSystem(options.FileSystem, loggerFactory.CreateLogger<VirtualFileSystem>());
            AddOwned("VFS", virtualFileSystem);
            VirtualFileSystem = virtualFileSystem;

            var rootProvider = options.CreateRootProvider(virtualFileSystem, loggerFactory);
            AddOwned("root provider", rootProvider);
            RootProvider = options.Development.WrapRootProvider(rootProvider, loggerFactory);
            if (RootProvider != rootProvider)
                AddOwned("development root provider", RootProvider);

            var store = new NodeStore(RootProvider, loggerFactory.CreateLogger<NodeStore>());
            AddOwned("node store", store);
            Store = store;

            var canonicalProvider = options.CreateCanonicalNodeProvider(virtualFileSystem, loggerFactory);
            AddOwned("cnode provider", canonicalProvider);
            var facetProviders = options.CreateFacetProviders(canonicalProvider, loggerFactory);
            foreach (var facetProvider in facetProviders)
                AddOwned("facet provider", facetProvider);
            var graphCanonicalProvider = options.Development.WrapCanonicalNodeProvider(canonicalProvider, loggerFactory);
            if (graphCanonicalProvider != canonicalProvider)
                AddOwned("development cnode provider", graphCanonicalProvider);

            var nodeGraph = new NodeGraph(graphCanonicalProvider, new FacetProviderLocator(facetProviders), virtualFileSystem, loggerFactory.CreateLogger<NodeGraph>());
            AddOwned("node graph", nodeGraph);
            NodeGraph = nodeGraph;
            PathCasingResolver = new VFSNodePathCasingResolver(virtualFileSystem, loggerFactory.CreateLogger<VFSNodePathCasingResolver>());

            DesktopShell = options.CreateDesktopShell(loggerFactory);
            AddOwned("desktop shell", DesktopShell);

            ActionResolver = NodeActionResolvers.CreateDefault(loggerFactory, DesktopShell);
            AddOwned("action resolver", ActionResolver);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not create the core services, disposing the {ServiceCount} created so far", _ownedServices.Count);
            Dispose();
            throw;
        }
        _logger.LogInformation("Created the core services: VFS over {FileSystem}, root provider {RootProvider}, desktop shell {DesktopShell}",
            options.FileSystem.GetType().Name, RootProvider.GetType().Name, DesktopShell?.GetType().Name ?? "none");
    }

    /// <summary>
    /// Disposes everything created here that is <see cref="IDisposable"/>, in reverse order of creation
    /// </summary>
    /// <remarks>
    /// A service that fails to dispose is logged and skipped, so the others are still disposed.
    /// Visitors, eg. browsers and windows, should be disposed before, so they release their leases on a working store.
    /// </remarks>
    public void Dispose()
    {
        if (_isDisposed)
            return;
        _isDisposed = true;

        _logger.LogDebug("Disposing the core services");
        for (var index = _ownedServices.Count - 1; index >= 0; index--)
        {
            var (name, service) = _ownedServices[index];
            try
            {
                _logger.LogDebug("Disposing the {ServiceName} {ServiceType}", name, service.GetType().Name);
                service.Dispose();
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Could not dispose the {ServiceName} {ServiceType}, going on with the others", name, service.GetType().Name);
            }
        }
        _ownedServices.Clear();
        _logger.LogInformation("Disposed the core services");
    }

    /// <summary>
    /// Takes ownership of <paramref name="service"/> if it holds resources, ie. is <see cref="IDisposable"/>
    /// </summary>
    private void AddOwned(string name, object? service)
    {
        if (service is IDisposable disposable)
            _ownedServices.Add((name, disposable));
    }

    private readonly ILogger<CoreServices> _logger;
    private readonly List<(string Name, IDisposable Service)> _ownedServices = [];
    private bool _isDisposed;
}
