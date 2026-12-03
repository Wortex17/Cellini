using System.ComponentModel;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Cellini.Client.AvlGui.Threading;
using Cellini.Client.AvlGui.Windowing;
using Cellini.Core.Actions;
using Cellini.Core.Assets;
using Cellini.Core.Development;
using Cellini.Core.Graph;
using Cellini.Core.Logging;
using Cellini.Core.Sessions;
using Cellini.UI.Appearance;
using Cellini.UI.Preferences;
using Cellini.UI.Windowing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Client.AvlGui;

public partial class App : Application
{
    /// <summary>
    /// Logs nothing and has no runtime, eg. for the visual designer and headless tests
    /// </summary>
    public App() : this(NullLoggerFactory.Instance, null)
    {
    }

    /// <param name="loggerFactory">Creates the loggers of everything the app creates. Owned by the caller, which disposes it after the app exited.</param>
    /// <param name="services">The services of the started runtime, owned by the caller; <c>null</c> without a runtime, which shows no windows</param>
    public App(ILoggerFactory loggerFactory, IServiceProvider? services)
    {
        _loggerFactory = loggerFactory;
        _services = services;
        _logger = loggerFactory.CreateLogger<App>();
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        _logger.LogDebug("Avalonia is initialized, lifetime {Lifetime}", ApplicationLifetime?.GetType().Name);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && _services is not null)
            StartDesktop(desktop, _services);

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Shows the app in the theme of <paramref name="appearance"/> from now on, following its changes
    /// </summary>
    /// <remarks>Changes are expected on the UI thread, ie. from the GUI or the preferences it changed.</remarks>
    public void FollowAppearance(AppearanceSettings appearance)
    {
        ApplyThemeMode(appearance.ThemeMode);
        appearance.PropertyChanged += HandleAppearancePropertyChanged;
    }

    /// <summary>
    /// Opens the session the command line or the app preferences pick, and restores its windows; see docs/SessionsDesign.md
    /// </summary>
    /// <remarks>Quits if the session cannot be opened, eg. another process runs it with this client, as a session's windows are only hosted by one.</remarks>
    private void StartDesktop(IClassicDesktopStyleApplicationLifetime desktop, IServiceProvider services)
    {
        var launchOptions = LaunchOptions.Parse(desktop.Args ?? [], out var errors);
        StartupLog.LogOptionErrors(_logger, errors);
        _logger.LogDebug("Launch options: {WindowCount} windows {WindowSpecs}, ignores window placement {IgnoresWindowPlacement}",
            launchOptions.Windows.Count, launchOptions.Windows, launchOptions.IgnoresWindowPlacement);

        var runtimePreferences = services.GetRequiredService<RuntimePreferences>();
        _logger.LogInformation("Cellini user folder: {UserFolderPath}", runtimePreferences.User.FolderPath);
        // The preferences follow their files, so changes of other runtimes come in on other threads
        var appPreferences = new UserPreferences(runtimePreferences.App, new AvaloniaUIDispatcher());
        var appearance = new AppearanceSettings(appPreferences);
        FollowAppearance(appearance);

        var catalog = services.GetRequiredService<IUserSessionCatalog>();
        var sessionSelector = catalog.GetStartSelector();
        if (!catalog.TryOpen(sessionSelector, out var session, out var openError))
        {
            QuitOnStart(desktop, openError);
            return;
        }
        _logger.LogInformation("Starting with session {SessionName}, picked by {SessionSelector}", session.Name, sessionSelector);
        if (services.GetRequiredService<DevelopmentOptions>().MinimumDiscoveryTime is { } minimumDiscoveryTime)
            _logger.LogWarning("Every discovery takes at least {MinimumDiscoveryTime}, as asked by {OptionName}", minimumDiscoveryTime.ToString(), DevelopmentOptions.MinimumDiscoveryTimeOption);
        // One runtime for the whole app, so every window shares the VFS, the node graph and their watchers
        var host = new SessionWindowHost(desktop, catalog, runtimePreferences, appPreferences, appearance, services.GetRequiredService<INodeGraph>(),
            services.GetRequiredService<INodePathCasingResolver>(), services.GetRequiredService<INodeActionResolver>(),
            services.GetRequiredService<IAssetProvider>(), _loggerFactory);
        desktop.Startup += (_, _) => _logger.LogDebug("The desktop lifetime started");
        desktop.Exit += (_, e) =>
        {
            _logger.LogInformation("The desktop lifetime exits with code {ExitCode}", e.ApplicationExitCode);
            appearance.Dispose();
            appPreferences.Dispose();
        };
        if (!host.TryOpenStartSession(session, launchOptions, out var startError))
        {
            QuitOnStart(desktop, startError);
            return;
        }
        // Once the start session opened its client, every override had its chance to be read
        catalog.LogUnclaimedOverrides();
    }

    private void QuitOnStart(IClassicDesktopStyleApplicationLifetime desktop, string? error)
    {
        _logger.LogError("Could not start: {StartError}", error);
        // Shutting down from Startup stops the dispatcher before its main loop runs, which then throws; see docs/AvaloniaQuirks.md
        desktop.Startup += (_, _) => Dispatcher.UIThread.Post(() => desktop.Shutdown(1));
    }

    private void HandleAppearancePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is AppearanceSettings appearance && e.PropertyName == nameof(AppearanceSettings.ThemeMode))
            ApplyThemeMode(appearance.ThemeMode);
    }

    private void ApplyThemeMode(ThemeMode themeMode)
    {
        _logger.LogDebug("Applying the theme mode {ThemeMode}", themeMode);
        // The default variant follows the operating system
        RequestedThemeVariant = themeMode switch
        {
            ThemeMode.Light => ThemeVariant.Light,
            ThemeMode.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }

    private readonly ILoggerFactory _loggerFactory;
    private readonly IServiceProvider? _services;
    private readonly ILogger<App> _logger;
}
