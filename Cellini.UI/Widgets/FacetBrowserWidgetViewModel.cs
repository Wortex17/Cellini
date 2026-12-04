using Cellini.Core.Actions;
using Cellini.Core.Assets;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.UI.Appearance;
using Cellini.UI.Preferences;
using Cellini.UI.Sessions;
using Cellini.UI.Threading;
using Cellini.UI.Widgets.LocationBar;
using Cellini.UI.Widgets.FolderContent;
using Cellini.UI.Widgets.FolderTree;
using Cellini.UI.Widgets.NodeActions;
using Cellini.UI.Widgets.SessionMenu;
using Cellini.UI.Widgets.StatusBar;
using Microsoft.Extensions.Logging;

namespace Cellini.UI.Widgets;

/// <summary>
/// An Explorer-like browser made of independent pane widgets that share one <see cref="INodeGraphBrowser"/>:
/// location bar, folder tree, folder content and status bar.
/// The folder tree fills the Navigator pane and the folder content the Browser pane, see docs/WindowLayout.md.
/// </summary>
/// <remarks>The file browser paradigm: the browser materializes its location with <c>fs</c>, and every widget expands what it shows with <c>fs</c>.</remarks>
/// <remarks>Create on the UI thread, so the browser raises its events there. See docs/FacetBrowserWidget.md.</remarks>
public sealed class FacetBrowserWidgetViewModel : IDisposable
{
    public INodeGraphBrowser Browser { get; }

    public LocationBarViewModel LocationBar { get; }

    public FolderTreeViewModel FolderTree { get; }

    public FolderContentViewModel FolderContent { get; }

    public StatusBarViewModel StatusBar { get; }

    /// <summary>
    /// The actions of the location, shared by the location bar and the folder content
    /// </summary>
    public NodeActionsViewModel LocationActions { get; }

    /// <param name="graph">The graph to browse, owned by the caller</param>
    /// <param name="casingResolver">Looks up the actual casing of addresses the user types</param>
    /// <param name="preferences">The GUI settings of the widgets, eg. column layouts; usually the ClientPreferences of the session, shared with its other windows</param>
    /// <param name="appearance">The app-wide appearance, applied by the client; switched from the status bar</param>
    /// <param name="actionResolver">Finds the actions of the selection and the location, eg. opening files</param>
    /// <param name="assetProvider">Fetches assets for the widgets, eg. the icons of applications in the action menus</param>
    /// <param name="loggerFactory">Creates the loggers of the browser and the widgets</param>
    /// <param name="clearablePreferences">What the status bar clears, eg. scopes of the app and client preferences that hold GUI settings; <c>null</c> for <paramref name="preferences"/></param>
    /// <param name="sessionCommands">Window and session commands of the window showing the widget; <c>null</c> to offer none, which also leaves out opening folders in new windows</param>
    /// <param name="confirmationPresenter">Asks before actions that want that, eg. opening several windows; <c>null</c> to skip those actions</param>
    public FacetBrowserWidgetViewModel(INodeGraph graph, INodePathCasingResolver casingResolver, IUIDispatcher dispatcher, IUserPreferences preferences, AppearanceSettings appearance, INodeActionResolver actionResolver,
        IAssetProvider assetProvider, ILoggerFactory loggerFactory, IReadOnlyList<IUserPreferences>? clearablePreferences = null, IWindowSessionCommands? sessionCommands = null, INodeActionConfirmationPresenter? confirmationPresenter = null)
    {
        Browser = new FacetBrowser(graph, loggerFactory.CreateLogger<FacetBrowser>(), FacetFilter.Of(FsFacetData.Facet));

        var actionContext = new NodeActionContext(Browser, sessionCommands is null ? null : new WindowSessionFacetBrowserHost(sessionCommands, Browser));
        var actionRunner = new NodeActionRunner(confirmationPresenter, loggerFactory.CreateLogger<NodeActionRunner>());
        LocationActions = new NodeActionsViewModel(actionResolver, actionContext, actionRunner, assetProvider, dispatcher, loggerFactory.CreateLogger<NodeActionsViewModel>());
        _selectionActions = new NodeActionsViewModel(actionResolver, actionContext, actionRunner, assetProvider, dispatcher, loggerFactory.CreateLogger<NodeActionsViewModel>());

        LocationBar = new LocationBarViewModel(Browser, casingResolver, assetProvider, dispatcher, loggerFactory.CreateLogger<LocationBarViewModel>(), sessionCommands, LocationActions);
        FolderTree = new FolderTreeViewModel(Browser, dispatcher);
        FolderContent = new FolderContentViewModel(Browser, dispatcher, preferences, _selectionActions, LocationActions);
        StatusBar = new StatusBarViewModel(FolderContent, appearance, clearablePreferences ?? [preferences], sessionCommands is null ? null : new SessionMenuViewModel(sessionCommands));
        Browser.LocationChanged += HandleLocationChanged;
    }

    public Task NavigateAsync(NodePath path) => Browser.NavigateAsync(path);

    public void Dispose()
    {
        Browser.LocationChanged -= HandleLocationChanged;
        StatusBar.Dispose();
        FolderContent.Dispose();
        FolderTree.Dispose();
        LocationBar.Dispose();
        _selectionActions.Dispose();
        LocationActions.Dispose();
        Browser.Dispose();
    }

    private void HandleLocationChanged(object? sender, EventArgs e)
    {
        LocationActions.SetNodes(Browser.LocationNode is { } node ? [node] : []);
    }

    private readonly NodeActionsViewModel _selectionActions;
}
