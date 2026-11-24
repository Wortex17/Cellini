using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Cellini.AvaloniaUI.Threading;
using Cellini.Core.Store;
using Cellini.Core.VFS;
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
            var store = new NodeStore(new VFSNodeProvider());
            // Created on the UI thread, so the browser raises its events there
            var browserWidget = new FacetBrowserWidgetViewModel(store, new AvaloniaUIDispatcher());
            desktop.MainWindow = new MainWindow { DataContext = browserWidget };
            desktop.Exit += (_, _) => browserWidget.Dispose();

            // TODO Make the start location configurable
            var homePath = VFSPaths.TryFromNativePath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), out var path) ? path : VFSPaths.RootPath;
            _ = browserWidget.NavigateAsync(homePath);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
