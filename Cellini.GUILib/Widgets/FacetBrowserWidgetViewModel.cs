using Cellini.Core.Actions;
using Cellini.Core.NodeGraphR2;
using Cellini.Core.NodeGraphR2.FileSystem;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Sessions;
using Cellini.GUILib.Threading;
using Cellini.GUILib.Widgets.AddressBar;
using Cellini.GUILib.Widgets.FolderContent;
using Cellini.GUILib.Widgets.FolderTree;
using Cellini.GUILib.Widgets.NodeActions;
using Cellini.GUILib.Widgets.SessionMenu;
using Cellini.GUILib.Widgets.StatusBar;
using Microsoft.Extensions.Logging;

namespace Cellini.GUILib.Widgets;

/// <summary>
/// An Explorer-like browser made of independent pane widgets that share one <see cref="INodeGraphBrowser"/>:
/// address bar, folder tree, folder content and status bar.
/// </summary>
/// <remarks>The file browser paradigm: the browser materializes its location with <c>fs</c>, and every widget expands what it shows with <c>fs</c>.</remarks>
/// <remarks>Create on the UI thread, so the browser raises its events there. See docs/FacetBrowserWidget.md.</remarks>
public sealed class FacetBrowserWidgetViewModel : IDisposable
{
    public INodeGraphBrowser Browser { get; }

    public AddressBarViewModel AddressBar { get; }

    public FolderTreeViewModel FolderTree { get; }

    public FolderContentViewModel FolderContent { get; }

    public StatusBarViewModel StatusBar { get; }

    /// <summary>
    /// The actions of the location, shared by the address bar and the folder content
    /// </summary>
    public NodeActionsViewModel LocationActions { get; }

    /// <param name="graph">The graph to browse, owned by the caller</param>
    /// <param name="casingResolver">Looks up the actual casing of addresses the user types</param>
    /// <param name="preferences">The GUI settings of the widgets, eg. column layouts; usually the session preferences, shared with other windows of the session</param>
    /// <param name="appearance">The app-wide appearance, applied by the client; switched from the status bar</param>
    /// <param name="actionResolver">Finds the actions of the selection and the location, eg. opening files</param>
    /// <param name="loggerFactory">Creates the loggers of the browser and the widgets</param>
    /// <param name="appPreferences">The app preferences, cleared together with <paramref name="preferences"/> from the status bar; <c>null</c> if they are the same</param>
    /// <param name="sessionCommands">Window and session commands of the window showing the widget; <c>null</c> to offer none, which also leaves out opening folders in new windows</param>
    /// <param name="confirmationPresenter">Asks before actions that want that, eg. opening several windows; <c>null</c> to skip those actions</param>
    public FacetBrowserWidgetViewModel(INodeGraph graph, INodePathCasingResolver casingResolver, IUIDispatcher dispatcher, IUserPreferences preferences, AppearanceSettings appearance, INodeActionResolver actionResolver,
        ILoggerFactory loggerFactory, IUserPreferences? appPreferences = null, IWindowSessionCommands? sessionCommands = null, INodeActionConfirmationPresenter? confirmationPresenter = null)
    {
        Browser = new FacetBrowser(graph, loggerFactory.CreateLogger<FacetBrowser>(), FacetFilter.Of(FsFacetData.Facet));

        var actionContext = new NodeActionContext(Browser, sessionCommands is null ? null : new WindowSessionFacetBrowserHost(sessionCommands, Browser));
        var actionRunner = new NodeActionRunner(confirmationPresenter, loggerFactory.CreateLogger<NodeActionRunner>());
        LocationActions = new NodeActionsViewModel(actionResolver, actionContext, actionRunner, dispatcher, loggerFactory.CreateLogger<NodeActionsViewModel>());
        _selectionActions = new NodeActionsViewModel(actionResolver, actionContext, actionRunner, dispatcher, loggerFactory.CreateLogger<NodeActionsViewModel>());

        AddressBar = new AddressBarViewModel(Browser, casingResolver, dispatcher, loggerFactory.CreateLogger<AddressBarViewModel>(), sessionCommands, LocationActions);
        FolderTree = new FolderTreeViewModel(Browser, dispatcher);
        FolderContent = new FolderContentViewModel(Browser, dispatcher, preferences, _selectionActions, LocationActions);
        IReadOnlyList<IUserPreferences> clearablePreferences = appPreferences is null ? [preferences] : [appPreferences, preferences];
        StatusBar = new StatusBarViewModel(FolderContent, appearance, clearablePreferences, sessionCommands is null ? null : new SessionMenuViewModel(sessionCommands));
        Browser.LocationChanged += HandleLocationChanged;
    }

    public Task NavigateAsync(NodePath path) => Browser.NavigateAsync(path);

    public void Dispose()
    {
        Browser.LocationChanged -= HandleLocationChanged;
        StatusBar.Dispose();
        FolderContent.Dispose();
        FolderTree.Dispose();
        AddressBar.Dispose();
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
