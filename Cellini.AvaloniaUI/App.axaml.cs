using System.ComponentModel;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Cellini.AvaloniaUI.Threading;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Widgets;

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
            desktop.MainWindow = new MainWindow { DataContext = browserWidget };
            desktop.Exit += (_, _) =>
            {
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
