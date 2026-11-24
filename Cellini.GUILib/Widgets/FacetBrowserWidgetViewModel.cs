using Cellini.Core.Browsing;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Threading;
using Cellini.GUILib.Widgets.AddressBar;
using Cellini.GUILib.Widgets.FolderContent;
using Cellini.GUILib.Widgets.FolderTree;
using Cellini.GUILib.Widgets.StatusBar;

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

    /// <param name="preferences">The user's GUI settings, shared with other widgets of the app</param>
    /// <param name="appearance">The app-wide appearance, applied by the client; switched from the status bar</param>
    public FacetBrowserWidgetViewModel(INodeStore store, IUIDispatcher dispatcher, IUserPreferences preferences, AppearanceSettings appearance)
    {
        Browser = new FacetBrowser(store);
        AddressBar = new AddressBarViewModel(Browser, store, dispatcher);
        FolderTree = new FolderTreeViewModel(store, Browser, dispatcher);
        FolderContent = new FolderContentViewModel(Browser, dispatcher, preferences);
        StatusBar = new StatusBarViewModel(FolderContent, appearance, preferences);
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
