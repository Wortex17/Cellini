using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Cellini.AvaloniaUI.Windowing;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Sessions;
using Cellini.GUILib.Users;
using Cellini.GUILib.Windowing;

namespace Cellini.AvaloniaUI;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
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
        foreach (var error in errors)
            Trace.TraceWarning(error);

        var user = CelliniUser.FromHostUser(HostUser.Current);
        var appPreferences = new UserPreferences(user.PreferencesFilePath);
        var appearance = new AppearanceSettings(appPreferences);
        FollowAppearance(appearance);

        var catalog = new SessionCatalog(user);
        catalog.DeleteLeftoverTemporarySessions();
        if (LegacyPreferencesMigration.HasSessionKeys(appPreferences))
            LegacyPreferencesMigration.MoveSessionKeys(appPreferences, catalog.Open(SessionNames.Default).Preferences);

        var sessionSettings = new SessionSettings(appPreferences);
        var session = catalog.Open(launchOptions.Session ?? sessionSettings.StartWith, sessionSettings.LastSessionName);
        var host = new SessionWindowHost(desktop, catalog, sessionSettings, appPreferences, appearance, new NodeStore(new VFSNodeProvider()));
        desktop.Exit += (_, _) => appearance.Dispose();
        if (!host.TryOpenStartSession(session, launchOptions, out var startError))
        {
            Trace.TraceError(startError);
            Console.Error.WriteLine(startError);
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
        // The default variant follows the operating system
        RequestedThemeVariant = themeMode switch
        {
            ThemeMode.Light => ThemeVariant.Light,
            ThemeMode.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }
}
