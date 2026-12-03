using Cellini.Client.AvlGui.Widgets;
using Cellini.Core.Graph;
using Cellini.Core.Sessions;
using Cellini.UI.Preferences;
using Cellini.UI.Sessions;
using Cellini.UI.Widgets;
using Cellini.UI.Widgets.NodeActions;
using Microsoft.Extensions.Logging;

namespace Cellini.Client.AvlGui.Windowing;

/// <summary>
/// A <see cref="MainWindow"/> shown by the <see cref="SessionWindowHost"/>, with what belongs to it. Hands the window's session commands to the host.
/// Asks before node actions as dialogs of the window.
/// </summary>
internal sealed class HostedWindow : IWindowSessionCommands, INodeActionConfirmationPresenter, IDisposable
{
    public UserSession Session => SessionWindows.Session;

    public SessionWindows SessionWindows { get; }

    public SessionWindow Client { get; }

    public MainWindow Window { get; }

    public FacetBrowserWidgetViewModel ViewModel { get; }

    public WindowPlacementTracker PlacementTracker { get; }

    /// <returns>The layouts of the widgets in the ClientPreferences of the session, eg. columns; cleared from the status bar</returns>
    public UserPreferencesScope LayoutPreferences { get; }

    public HostedWindow(SessionWindowHost host, SessionWindows sessionWindows, SessionWindow client, Func<HostedWindow, FacetBrowserWidgetViewModel> createViewModel,
        ILoggerFactory loggerFactory)
    {
        _host = host;
        SessionWindows = sessionWindows;
        Client = client;
        LayoutPreferences = new UserPreferencesScope(sessionWindows.ClientPreferences, UserPreferencesContext.KeyPrefix);
        ViewModel = createViewModel(this);
        Window = new MainWindow { DataContext = ViewModel };
        PlacementTracker = new WindowPlacementTracker(Window, new UI.Windowing.WindowPlacementStore(client.Preferences, sessionWindows.ClientPreferences),
            loggerFactory.CreateLogger<WindowPlacementTracker>());
        _locationTracker = new BrowserLocationTracker(ViewModel.Browser, client.Preferences);
    }

    public IReadOnlyList<string> GetSessionNames() => _host.GetSessionNames();

    public void OpenNewWindow(NavigationHistory? history = null) => _host.OpenNewWindow(this, history);

    public void SwitchSession(UserSessionSelector selector) => _host.SwitchSession(this, selector);

    public void OpenSession(UserSessionSelector selector) => _host.OpenSession(this, selector);

    public Task ShowAsync(NodeActionConfirmationViewModel confirmation) => NodeActionConfirmationWindow.ShowAsync(confirmation, Window);

    public void Dispose()
    {
        _locationTracker.Dispose();
        PlacementTracker.Dispose();
        ViewModel.Dispose();
        LayoutPreferences.Dispose();
    }

    private readonly SessionWindowHost _host;
    private readonly BrowserLocationTracker _locationTracker;
}
