using System.IO.Abstractions;
using Cellini.Core.Actions;
using Cellini.Core.Assets;
using Cellini.Core.Desktop;
using Cellini.Core.Desktop.Linux;
using Cellini.Core.Desktop.Windows;
using Cellini.Core.Development;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.Logging;
using Cellini.Core.Preferences;
using Cellini.Core.Sessions;
using Cellini.Core.Users;
using Cellini.Core.VFS;
using Cellini.Core.VFS.Watching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Hosting;

/// <summary>
/// Builds a Cellini runtime on the .NET Generic Host. <see cref="CreateBarebones"/> is the barebones setup with the Core services only,
/// which <c>CelliniRT.CreateCommonBuilder</c> extends with the Cellini modules. See design/Modules.md.
/// </summary>
/// <remarks>
/// The Core services are added as defaults with <c>TryAdd</c> when <see cref="Build"/> runs, so services registered before replace them,
/// eg. a test's own <see cref="IFileSystem"/> or cnode provider, or <see cref="VFSWatchOptions"/> with another capacity for watching. The default <c>fs</c> provider comes with the default cnode provider only,
/// as another cnode provider brings its own, eg. the synthetic one of <c>Cellini.Testkit</c>.
/// Logging is configured from the command line, see <see cref="LoggingCommandLine"/>. Until the host is built, problems go to a bootstrap logger on the console.
/// One host is one RuntimeSession.
/// </remarks>
public sealed class CelliniHostBuilder : IHostApplicationBuilder
{
    public IDictionary<object, object> Properties => ((IHostApplicationBuilder)_inner).Properties;

    public IConfigurationManager Configuration => _inner.Configuration;

    public IHostEnvironment Environment => _inner.Environment;

    public ILoggingBuilder Logging => _inner.Logging;

    public IMetricsBuilder Metrics => _inner.Metrics;

    public IServiceCollection Services => _inner.Services;

    public CelliniHostSettings Settings { get; }

    /// <returns>The modules added so far, in order</returns>
    public IReadOnlyList<ICelliniModule> Modules => _modules;

    private CelliniHostBuilder(string[] args, CelliniHostSettings settings)
    {
        Settings = settings;
        _bootstrapLoggerFactory = LoggerFactory.Create(builder => builder.AddSimpleConsole(options => options.SingleLine = true).AddDebug());
        _bootstrapLogger = _bootstrapLoggerFactory.CreateLogger<CelliniHostBuilder>();
        _inner = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { Args = args });

        var loggingConfiguration = LoggingCommandLine.ReadConfiguration(args, CreateLoggingDefaults(settings), out var loggingErrors);
        // The console options come from the configuration, so the command line may change them
        _inner.Logging.AddConfiguration(loggingConfiguration).AddConsole().AddDebug();
        var developmentOptions = DevelopmentOptions.Parse(args, out var developmentErrors);
        _inner.Services.AddSingleton(developmentOptions);
        var preferenceOptions = PreferenceLaunchOptions.Parse(args, out var preferenceErrors);
        _inner.Services.AddSingleton(preferenceOptions);
        StartupLog.LogOptionErrors(_bootstrapLogger, [.. loggingErrors, .. developmentErrors, .. preferenceErrors]);
    }

    /// <summary>
    /// Creates the barebones setup: the Core services, eg. the VFS, the node graph with <c>fs</c>, the node actions and the desktop shell, and logging.
    /// </summary>
    /// <param name="args">The command line, read for logging and development options. Other arguments are left to the client.</param>
    public static CelliniHostBuilder CreateBarebones(string[] args, CelliniHostSettings? settings = null)
    {
        return new CelliniHostBuilder(args, settings ?? CelliniHostSettings.Default);
    }

    /// <summary>
    /// Adds a module: creates it and lets it configure the builder right away.
    /// </summary>
    /// <remarks>A module added twice is configured once. A module that fails to configure fails the launch.</remarks>
    /// <exception cref="InvalidOperationException">When the host was built already.</exception>
    public CelliniHostBuilder AddRuntimeModule<TModule>() where TModule : ICelliniModule, new()
    {
        if (_isBuilt)
            throw new InvalidOperationException($"{typeof(TModule).Name} was added after the host was built. Add modules before calling {nameof(Build)}.");
        if (_modules.Any(module => module is TModule))
            return this;

        var module = new TModule();
        try
        {
            module.Configure(this);
        }
        catch (Exception exception)
        {
            _bootstrapLogger.LogCritical(exception, "The module {ModuleName} failed to configure, so the runtime cannot start", typeof(TModule).Name);
            throw;
        }
        _modules.Add(module);
        _bootstrapLogger.LogDebug("Added the module {ModuleName}", typeof(TModule).Name);
        return this;
    }

    public void ConfigureContainer<TContainerBuilder>(IServiceProviderFactory<TContainerBuilder> factory, Action<TContainerBuilder>? configure = null) where TContainerBuilder : notnull
    {
        _inner.ConfigureContainer(factory, configure);
    }

    /// <summary>
    /// Adds the Core services that were not registered before, and builds the host. Start it to start the modules.
    /// </summary>
    /// <exception cref="InvalidOperationException">When the host was built already.</exception>
    public IHost Build()
    {
        if (_isBuilt)
            throw new InvalidOperationException("The host was built already. Create a new builder for another runtime.");
        _isBuilt = true;
        AddCoreServices();
        try
        {
            return _inner.Build();
        }
        finally
        {
            // From now on the host logs
            _bootstrapLoggerFactory.Dispose();
        }
    }

    private static Dictionary<string, string?> CreateLoggingDefaults(CelliniHostSettings settings)
    {
        var defaults = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Console:LogToStandardErrorThreshold"] = settings.StandardErrorThreshold.ToString(),
        };
        foreach (var (key, value) in settings.LoggingDefaults ?? new Dictionary<string, string?>())
            defaults[key] = value;
        return defaults;
    }

    private void AddCoreServices()
    {
        var services = _inner.Services;
        services.TryAddSingleton<IFileSystem>(_ => new FileSystem());
        services.TryAddSingleton(provider => VFSWatchOptions.CreateDefault(provider.GetRequiredService<IFileSystem>()));
        services.TryAddSingleton<IVirtualFileSystem>(provider => new VirtualFileSystem(provider.GetRequiredService<IFileSystem>(), provider.GetRequiredService<ILogger<VirtualFileSystem>>(),
            watchOptions: provider.GetRequiredService<VFSWatchOptions>()));

        // One AssetServer serves both sides; disposed with the container, which deletes every asset
        services.TryAddSingleton<AssetServer>();
        services.TryAddSingleton<IAssetHost>(provider => provider.GetRequiredService<AssetServer>());
        services.TryAddSingleton<IAssetProvider>(provider => provider.GetRequiredService<AssetServer>());

        // The fs provider of the VFS backed cnode provider; another cnode provider brings its own
        if (!services.Any(descriptor => descriptor.ServiceType == typeof(ICanonicalNodeProvider)))
        {
            services.AddSingleton<ICanonicalNodeProvider, VFSCanonicalNodeProvider>();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IFacetProvider, FsFacetProvider>());
            services.AddHostedService<FsFacetIcon>();
        }
        services.TryAddSingleton<IFacetProviderLocator>(provider => new FacetProviderLocator(provider.GetServices<IFacetProvider>()));
        services.TryAddSingleton<INodeGraph>(provider => new NodeGraph(
            provider.GetRequiredService<DevelopmentOptions>().WrapCanonicalNodeProvider(provider.GetRequiredService<ICanonicalNodeProvider>(), provider.GetRequiredService<ILoggerFactory>()),
            provider.GetRequiredService<IFacetProviderLocator>(),
            provider.GetRequiredService<IVirtualFileSystem>(),
            provider.GetRequiredService<ILogger<NodeGraph>>()));
        services.TryAddSingleton<INodePathCasingResolver, VFSNodePathCasingResolver>();

        if (Settings.IsDesktopShellEnabled)
        {
            if (OperatingSystem.IsWindows())
                services.TryAddSingleton<IDesktopShell, WindowsDesktopShell>();
            else if (OperatingSystem.IsLinux())
                services.TryAddSingleton<IDesktopShell, LinuxDesktopShell>();
            else
                _bootstrapLogger.LogWarning("No desktop shell for {OperatingSystem}, files cannot be opened with their default applications", System.Environment.OSVersion);
        }
        services.TryAddEnumerable(ServiceDescriptor.Singleton<INodeActionProvider, BrowsingNodeActionProvider>());
        if (services.Any(descriptor => descriptor.ServiceType == typeof(IDesktopShell)))
            services.TryAddEnumerable(ServiceDescriptor.Singleton<INodeActionProvider, DesktopShellNodeActionProvider>());
        services.TryAddSingleton<INodeActionResolver>(provider => new NodeActionResolver(provider.GetServices<INodeActionProvider>(), provider.GetRequiredService<ILogger<NodeActionResolver>>()));

        // The same instance lists the modules and runs them with the host
        IReadOnlyList<ICelliniModule> modules = [.. _modules];
        services.AddSingleton(provider => new RuntimeModules(modules, provider, provider.GetRequiredService<ILogger<RuntimeModules>>()));
        services.AddSingleton<IRuntimeModules>(provider => provider.GetRequiredService<RuntimeModules>());
        services.AddHostedService(provider => provider.GetRequiredService<RuntimeModules>());

        // Preferences and sessions; nothing is opened before something asks for it, apart from cleaning up stale temporary sessions at start
        services.TryAddSingleton(_ => CelliniUser.FromHostUser(HostUser.Current));
        services.TryAddSingleton(provider => RuntimeSession.Create(provider.GetRequiredService<PreferenceLaunchOptions>().IsReadOnly));
        services.TryAddSingleton<IPreferenceCodec>(PlainJsonPreferenceCodec.Instance);
        services.TryAddSingleton(provider => new RuntimePreferences(provider.GetRequiredService<CelliniUser>(), provider.GetRequiredService<RuntimeSession>(),
            provider.GetRequiredService<PreferenceLaunchOptions>(), provider.GetRequiredService<IFileSystem>(), provider.GetRequiredService<IVirtualFileSystem>(),
            provider.GetRequiredService<IPreferenceCodec>(), provider.GetRequiredService<ILogger<PreferenceStore>>(), provider.GetRequiredService<ILogger<RuntimePreferences>>()));
        services.TryAddSingleton<IUserSessionCatalog>(provider => new UserSessionCatalog(provider.GetRequiredService<RuntimePreferences>(), provider.GetRequiredService<PreferenceLaunchOptions>(),
            provider.GetRequiredService<IFileSystem>(), provider.GetRequiredService<IVirtualFileSystem>(), provider.GetRequiredService<IPreferenceCodec>(),
            provider.GetRequiredService<ILoggerFactory>()));
        services.AddHostedService<TemporarySessionCleanup>();
    }

    private readonly HostApplicationBuilder _inner;
    private readonly ILoggerFactory _bootstrapLoggerFactory;
    private readonly ILogger<CelliniHostBuilder> _bootstrapLogger;
    private readonly List<ICelliniModule> _modules = [];
    private bool _isBuilt;
}
