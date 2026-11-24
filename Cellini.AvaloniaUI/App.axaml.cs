using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Cellini.AvaloniaUI.Threading;
using Cellini.AvaloniaUI.Windowing;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Widgets;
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
        {
            var preferences = new UserPreferences(UserPreferences.DefaultFilePath);
            var appearance = new AppearanceSettings(preferences);
            FollowAppearance(appearance);

            var store = new NodeStore(new VFSNodeProvider());
            // Created on the UI thread, so the browser raises its events there
            var browserWidget = new FacetBrowserWidgetViewModel(store, new AvaloniaUIDispatcher(), preferences, appearance);
            var window = new MainWindow { DataContext = browserWidget };
            var placementTracker = PlaceMainWindow(window, desktop.Args ?? [], new WindowPlacementStore(preferences));
            desktop.MainWindow = window;
            desktop.Exit += (_, _) =>
            {
                placementTracker.Dispose();
                browserWidget.Dispose();
                appearance.Dispose();
            };

            // TODO Make the start location configurable
            var homePath = VFSPaths.TryFromNativePath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), out var path) ? path : VFSPaths.RootPath;
            _ = browserWidget.NavigateAsync(homePath);
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Places <paramref name="window"/> before it is shown: as given by <c>--window</c>, otherwise where the last window was,
    /// unless <c>--ignore-last-window</c> is given; see <see cref="LaunchOptions"/>. Then tracks it as the new last window.
    /// </summary>
    private static WindowPlacementTracker PlaceMainWindow(Window window, IReadOnlyList<string> args, WindowPlacementStore placementStore)
    {
        var launchOptions = LaunchOptions.Parse(args, out var errors);
        foreach (var error in errors)
            Trace.TraceWarning(error);
        // TODO Open one window per --window once there are several windows
        if (launchOptions.Windows.Count > 1)
            Trace.TraceWarning($"Only one window is supported yet; using the first of {launchOptions.Windows.Count} --window options.");

        var screens = WindowPlacementTracker.DescribeScreens(window);
        WindowPlacement? placement = null;
        if (launchOptions.Windows.Count > 0)
            placement = WindowPlacementResolver.FromSpec(launchOptions.Windows[0], screens, (window.Width, window.Height));
        else if (!launchOptions.IgnoresLastWindow && placementStore.TryGetLast(out var lastPlacement))
            placement = WindowPlacementResolver.FitToScreens(lastPlacement, screens);

        var tracker = new WindowPlacementTracker(window, placementStore);
        if (placement is not null)
            tracker.Apply(placement, screens);
        return tracker;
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
