using Cellini.AvaloniaUI.Widgets;
using Cellini.Core.NodeGraphR2;
using Cellini.GUILib.Sessions;
using Cellini.GUILib.Widgets;
using Cellini.GUILib.Widgets.NodeActions;
using Microsoft.Extensions.Logging;

namespace Cellini.AvaloniaUI.Windowing;

/// <summary>
/// A <see cref="MainWindow"/> shown by the <see cref="SessionWindowHost"/>, with what belongs to it. Hands the window's session commands to the host.
/// Asks before node actions as dialogs of the window.
/// </summary>
internal sealed class HostedWindow : IWindowSessionCommands, INodeActionConfirmationPresenter, IDisposable
{
    public Session Session => SessionWindows.Session;

    public SessionWindows SessionWindows { get; }

    public SessionWindow Client { get; }

    public MainWindow Window { get; }

    public FacetBrowserWidgetViewModel ViewModel { get; }

    public WindowPlacementTracker PlacementTracker { get; }

    public HostedWindow(SessionWindowHost host, SessionWindows sessionWindows, SessionWindow client, Func<HostedWindow, FacetBrowserWidgetViewModel> createViewModel,
        ILoggerFactory loggerFactory)
    {
        _host = host;
        SessionWindows = sessionWindows;
        Client = client;
        ViewModel = createViewModel(this);
        Window = new MainWindow { DataContext = ViewModel };
        PlacementTracker = new WindowPlacementTracker(Window, new GUILib.Windowing.WindowPlacementStore(client.Preferences, sessionWindows.Session.Preferences),
            loggerFactory.CreateLogger<WindowPlacementTracker>());
        _locationTracker = new BrowserLocationTracker(ViewModel.Browser, client.Preferences);
    }

    public IReadOnlyList<string> GetSessionNames() => _host.GetSessionNames();

    public void OpenNewWindow(NavigationHistory? history = null) => _host.OpenNewWindow(this, history);

    public void SwitchSession(SessionSelector selector) => _host.SwitchSession(this, selector);

    public void OpenSession(SessionSelector selector) => _host.OpenSession(this, selector);

    public Task ShowAsync(NodeActionConfirmationViewModel confirmation) => NodeActionConfirmationWindow.ShowAsync(confirmation, Window);

    public void Dispose()
    {
        _locationTracker.Dispose();
        PlacementTracker.Dispose();
        ViewModel.Dispose();
    }

    private readonly SessionWindowHost _host;
    private readonly BrowserLocationTracker _locationTracker;
}
