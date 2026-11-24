using System.ComponentModel;
using System.IO.Abstractions;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Cellini.AvaloniaUI.Windowing;
using Cellini.Core.Actions;
using Cellini.Core.Desktop;
using Cellini.Core.Development;
using Cellini.Core.Logging;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Sessions;
using Cellini.GUILib.Users;
using Cellini.GUILib.Windowing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.AvaloniaUI;

public partial class App : Application
{
    /// <summary>
    /// Logs nothing, eg. for the visual designer and headless tests
    /// </summary>
    public App() : this(NullLoggerFactory.Instance)
    {
    }

    /// <param name="loggerFactory">Creates the loggers of everything the app creates. Owned by the caller, which disposes it after the app exited.</param>
    public App(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<App>();
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        _logger.LogDebug("Avalonia is initialized, lifetime {Lifetime}", ApplicationLifetime?.GetType().Name);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            StartDesktop(desktop);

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
    /// <remarks>Quits if the session is open in another process, as the session's windows are only hosted by one.</remarks>
    private void StartDesktop(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var launchOptions = LaunchOptions.Parse(desktop.Args ?? [], out var errors);
        StartupLog.LogOptionErrors(_logger, errors);
        _logger.LogDebug("Launch options: session {SessionSelector}, {WindowCount} windows {WindowSpecs}, ignores window placement {IgnoresWindowPlacement}",
            launchOptions.Session?.ToString() ?? "from preferences", launchOptions.Windows.Count, launchOptions.Windows, launchOptions.IgnoresWindowPlacement);

        var user = CelliniUser.FromHostUser(HostUser.Current);
        _logger.LogInformation("Cellini user folder: {UserFolderPath}", user.FolderPath);
        var appPreferences = new UserPreferences(user.PreferencesFilePath, _loggerFactory.CreateLogger<UserPreferences>());
        var appearance = new AppearanceSettings(appPreferences);
        FollowAppearance(appearance);

        var catalog = new SessionCatalog(user, _loggerFactory);
        catalog.DeleteLeftoverTemporarySessions();
        if (LegacyPreferencesMigration.HasSessionKeys(appPreferences))
        {
            _logger.LogInformation("Moving session preferences from the app preferences to the session {SessionName}", SessionNames.Default);
            LegacyPreferencesMigration.MoveSessionKeys(appPreferences, catalog.Open(SessionNames.Default).Preferences);
        }

        var sessionSettings = new SessionSettings(appPreferences);
        var sessionSelector = launchOptions.Session ?? sessionSettings.StartWith;
        var session = catalog.Open(sessionSelector, sessionSettings.LastSessionName);
        _logger.LogInformation("Starting with session {SessionName}, picked by {SessionSelector} from the {SelectorSource}",
            session.Name, sessionSelector.ToString(), launchOptions.Session is null ? "app preferences" : "command line");
        var developmentOptions = DevelopmentOptions.Parse(desktop.Args ?? [], out var developmentErrors);
        StartupLog.LogOptionErrors(_logger, developmentErrors);
        if (developmentOptions.MinimumDiscoveryTime is { } minimumDiscoveryTime)
            _logger.LogWarning("Every discovery takes at least {MinimumDiscoveryTime}, as asked by {OptionName}", minimumDiscoveryTime.ToString(), DevelopmentOptions.MinimumDiscoveryTimeOption);
        // One VFS for the whole app, so every component shares its listings and watchers
        var virtualFileSystem = new VirtualFileSystem(new FileSystem(), _loggerFactory.CreateLogger<VirtualFileSystem>());
        var rootProvider = developmentOptions.WrapRootProvider(new VFSNodeProvider(virtualFileSystem, _loggerFactory.CreateLogger<VFSNodeProvider>()), _loggerFactory);
        var store = new NodeStore(rootProvider, _loggerFactory.CreateLogger<NodeStore>());
        var actionResolver = NodeActionResolvers.CreateDefault(_loggerFactory, DesktopShells.CreateForCurrentPlatform(_loggerFactory));
        var host = new SessionWindowHost(desktop, catalog, sessionSettings, appPreferences, appearance, store, actionResolver, _loggerFactory);
        desktop.Startup += (_, _) => _logger.LogDebug("The desktop lifetime started");
        desktop.Exit += (_, e) =>
        {
            _logger.LogInformation("The desktop lifetime exits with code {ExitCode}", e.ApplicationExitCode);
            appearance.Dispose();
            virtualFileSystem.Dispose();
        };
        if (!host.TryOpenStartSession(session, launchOptions, out var startError))
        {
            _logger.LogError("Could not start: {StartError}", startError);
            // Shutting down from Startup stops the dispatcher before its main loop runs, which then throws; see docs/AvaloniaQuirks.md
            desktop.Startup += (_, _) => Dispatcher.UIThread.Post(() => desktop.Shutdown(1));
        }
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
    private readonly ILogger<App> _logger;
}
