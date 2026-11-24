using Cellini.Core.Browsing;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Sessions;
using Cellini.GUILib.Threading;
using Cellini.GUILib.Widgets.AddressBar;
using Cellini.GUILib.Widgets.FolderContent;
using Cellini.GUILib.Widgets.FolderTree;
using Cellini.GUILib.Widgets.SessionMenu;
using Cellini.GUILib.Widgets.StatusBar;
using Microsoft.Extensions.Logging;

namespace Cellini.GUILib.Widgets;

/// <summary>
/// An Explorer-like browser made of independent pane widgets that share one <see cref="IFacetBrowser"/>:
/// address bar, folder tree, folder content and status bar.
/// </summary>
/// <remarks>Create on the UI thread, so the browser raises its events there. See docs/FacetBrowserWidget.md.</remarks>
public sealed class FacetBrowserWidgetViewModel : IDisposable
{
    public IFacetBrowser Browser { get; }

    public AddressBarViewModel AddressBar { get; }

    public FolderTreeViewModel FolderTree { get; }

    public FolderContentViewModel FolderContent { get; }

    public StatusBarViewModel StatusBar { get; }

    /// <param name="preferences">The GUI settings of the widgets, eg. column layouts; usually the session preferences, shared with other windows of the session</param>
    /// <param name="appearance">The app-wide appearance, applied by the client; switched from the status bar</param>
    /// <param name="appPreferences">The app preferences, cleared together with <paramref name="preferences"/> from the status bar; <c>null</c> if they are the same</param>
    /// <param name="sessionCommands">Window and session commands of the window showing the widget; <c>null</c> to offer none</param>
    /// <param name="loggerFactory">Creates the loggers of the browser and the widgets</param>
    public FacetBrowserWidgetViewModel(INodeStore store, IUIDispatcher dispatcher, IUserPreferences preferences, AppearanceSettings appearance, ILoggerFactory loggerFactory,
        IUserPreferences? appPreferences = null, IWindowSessionCommands? sessionCommands = null)
    {
        Browser = new FacetBrowser(store, loggerFactory.CreateLogger<FacetBrowser>());
        AddressBar = new AddressBarViewModel(Browser, store, dispatcher, loggerFactory.CreateLogger<AddressBarViewModel>(), sessionCommands);
        FolderTree = new FolderTreeViewModel(store, Browser, dispatcher);
        FolderContent = new FolderContentViewModel(Browser, dispatcher, preferences);
        IReadOnlyList<IUserPreferences> clearablePreferences = appPreferences is null ? [preferences] : [appPreferences, preferences];
        StatusBar = new StatusBarViewModel(FolderContent, appearance, clearablePreferences, sessionCommands is null ? null : new SessionMenuViewModel(sessionCommands));
    }

    public Task NavigateAsync(NodePath path) => Browser.NavigateAsync(path);

    public void Dispose()
    {
        StatusBar.Dispose();
        FolderContent.Dispose();
        FolderTree.Dispose();
        AddressBar.Dispose();
        Browser.Dispose();
    }
}
