using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Cellini.Client.AvlGui.Threading;
using Cellini.Core.Actions;
using Cellini.Core.Assets;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.Sessions;
using Cellini.Core.VFS;
using Cellini.UI.Appearance;
using Cellini.UI.Preferences;
using Cellini.UI.Sessions;
using Cellini.UI.Widgets;
using Cellini.UI.Windowing;
using Microsoft.Extensions.Logging;

namespace Cellini.Client.AvlGui.Windowing;

/// <summary>
/// Shows the windows of the open sessions of the desktop app: restores them, opens new ones, switches sessions and keeps the sessions' windows when they close.
/// </summary>
/// <remarks>
/// Several sessions may be open at once, each opened with the client kind <see cref="ClientKind"/>. Which windows a session keeps is decided by its <see cref="SessionWindows"/>.
/// When the app shuts down, eg. on log off, all open windows are kept. The app quits once no window is open anymore.
/// Use from the UI thread. See docs/SessionsDesign.md.
/// </remarks>
public sealed class SessionWindowHost
{
    /// <summary>
    /// The client kind of the desktop GUI, which names its ClientPreferences in each session
    /// </summary>
    public const string ClientKind = "avlgui";

    /// <param name="appPreferences">The AppPreferences, of which the status bar clears the appearance</param>
    public SessionWindowHost(IClassicDesktopStyleApplicationLifetime desktop, IUserSessionCatalog catalog, RuntimePreferences runtimePreferences,
        IUserPreferences appPreferences, AppearanceSettings appearance, INodeGraph graph, INodePathCasingResolver casingResolver, INodeActionResolver actionResolver,
        IAssetProvider assetProvider, ILoggerFactory loggerFactory)
    {
        _assetProvider = assetProvider;
        _actionResolver = actionResolver;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<SessionWindowHost>();
        _sessionWindowsLogger = loggerFactory.CreateLogger<SessionWindows>();
        _catalog = catalog;
        _runtimePreferences = runtimePreferences;
        _appearancePreferences = new UserPreferencesScope(appPreferences, AppearanceSettings.KeyPrefix);
        _appearance = appearance;
        _graph = graph;
        _casingResolver = casingResolver;
        desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;
        desktop.ShutdownRequested += HandleShutdownRequested;
        desktop.Exit += HandleExit;
    }

    /// <summary>
    /// Opens the first session as <paramref name="options"/> say: the windows given by <c>--window</c>, or the session's stored windows.
    /// </summary>
    /// <remarks>Takes over <paramref name="session"/>, and closes it if it cannot be opened.</remarks>
    /// <returns><c>false</c> with a message if another process runs the session with this client</returns>
    public bool TryOpenStartSession(UserSession session, LaunchOptions options, out string? error)
    {
        if (!SessionWindows.TryOpen(session, ClientKind, _dispatcher, _sessionWindowsLogger, out var sessionWindows, out error))
            return false;
        _openSessions.Add(sessionWindows);

        if (options.Windows.Count > 0)
        {
            // The command line replaces the session's windows
            _logger.LogInformation("Opening {WindowCount} windows from the command line in place of the stored windows of session {SessionName}", options.Windows.Count, session.Name);
            sessionWindows.ForgetStoredWindows();
            foreach (var spec in options.Windows)
            {
                ShowWindow(sessionWindows, sessionWindows.AddNewWindow(), (window, screens) => WindowPlacementResolver.FromSpec(spec, screens, (window.Width, window.Height)), null);
            }
            return true;
        }

        ShowSessionWindows(sessionWindows, options.IgnoresWindowPlacement, null);
        return true;
    }

    internal IReadOnlyList<string> GetSessionNames() => _catalog.GetSessionNames();

    /// <summary>
    /// Opens a copy of <paramref name="source"/> in its session, cascaded from it, with a copy of its history
    /// </summary>
    /// <param name="history">The history the copy shows; <c>null</c> for the history of <paramref name="source"/></param>
    internal void OpenNewWindow(HostedWindow source, NavigationHistory? history)
    {
        if (!source.SessionWindows.IsOpen)
            return;
        history ??= source.ViewModel.Browser.CaptureHistory();
        _logger.LogDebug("Opening a copy of window {WindowId} of session {SessionName} at {Path}", source.Client.Id, source.Session.Name, history?.Current);
        var client = source.SessionWindows.AddNewWindow();
        CopyPreferences(source.Client.Preferences, client.Preferences);
        var sourcePlacement = source.PlacementTracker.CapturePlacement();
        ShowWindow(source.SessionWindows, client, (_, screens) => sourcePlacement is null ? null : WindowPlacementResolver.Cascade(sourcePlacement, 1, screens), history);
    }

    /// <summary>
    /// Opens the session <paramref name="selector"/> picks in place of <paramref name="source"/>'s session, which closes and keeps its windows
    /// </summary>
    internal void SwitchSession(HostedWindow source, UserSessionSelector selector)
    {
        if (_catalog.TryGetOpen(selector, out var open) && open == source.Session)
        {
            _logger.LogDebug("Window {WindowId} shows session {SessionName} already", source.Client.Id, open.Name);
            return;
        }
        _logger.LogInformation("Switching window {WindowId} from session {SourceSessionName} to {Selector}", source.Client.Id, source.Session.Name, selector);
        // A session without stored windows opens where the window was, as it replaces it
        if (!TryActivateOrOpen(selector, source.PlacementTracker.CapturePlacement(), cascadeSteps: 0))
            return;
        CloseSession(source.SessionWindows);
    }

    /// <summary>
    /// Opens the session <paramref name="selector"/> picks next to the open ones
    /// </summary>
    internal void OpenSession(HostedWindow source, UserSessionSelector selector)
    {
        _logger.LogInformation("Opening session {Selector} next to {SourceSessionName}", selector, source.Session.Name);
        TryActivateOrOpen(selector, source.PlacementTracker.CapturePlacement(), cascadeSteps: 1);
    }

    /// <summary>
    /// Brings the windows of the session <paramref name="selector"/> picks to the front if it is open, otherwise opens it
    /// </summary>
    /// <param name="fallbackPlacement">Where a session without stored windows opens its window, cascaded by <paramref name="cascadeSteps"/></param>
    private bool TryActivateOrOpen(UserSessionSelector selector, WindowPlacement? fallbackPlacement, int cascadeSteps)
    {
        if (_catalog.TryGetOpen(selector, out var open) && _openSessions.FirstOrDefault(sessionWindows => sessionWindows.Session == open) is { } openSession)
        {
            _logger.LogInformation("Session {SessionName} is open already, bringing its windows to the front", open.Name);
            foreach (var hosted in _windows.Where(hosted => hosted.SessionWindows == openSession))
                hosted.Window.Activate();
            return true;
        }
        if (!_catalog.TryOpen(selector, out var session, out var error)
            || !SessionWindows.TryOpen(session, ClientKind, _dispatcher, _sessionWindowsLogger, out var sessionWindows, out error))
        {
            _logger.LogWarning("Could not open session {Selector}: {OpenError}", selector, error);
            return false;
        }
        _openSessions.Add(sessionWindows);
        ShowSessionWindows(sessionWindows, false, fallbackPlacement is null ? null : screens => WindowPlacementResolver.Cascade(fallbackPlacement, cascadeSteps, screens));
        return true;
    }

    /// <summary>
    /// Shows the stored windows of <paramref name="sessionWindows"/>, or a new one if it stored none
    /// </summary>
    /// <param name="ignoresPlacement">Places the windows at the default placement, cascaded, instead of their stored ones</param>
    /// <param name="placeNewWindow">Where the new window opens if none is stored; <c>null</c> for the session's last placement</param>
    private void ShowSessionWindows(SessionWindows sessionWindows, bool ignoresPlacement, Func<IReadOnlyList<ScreenInfo>, WindowPlacement?>? placeNewWindow)
    {
        var restored = sessionWindows.RestoreStoredWindows();
        for (var index = 0; index < restored.Count; index++)
        {
            var cascadeSteps = index;
            var client = restored[index];
            ShowWindow(sessionWindows, client, (window, screens) =>
            {
                if (ignoresPlacement)
                    return WindowPlacementResolver.Cascade(WindowPlacementResolver.Default(screens, (window.Width, window.Height)), cascadeSteps, screens);
                var store = new WindowPlacementStore(client.Preferences, sessionWindows.ClientPreferences);
                return store.TryGetWindowPlacement(out var placement) || store.TryGetLastPlacement(out placement)
                    ? WindowPlacementResolver.FitToScreens(placement, screens)
                    : null;
            }, null);
        }
        if (restored.Count > 0)
            return;

        _logger.LogInformation("Session {SessionName} has no stored windows, opening a new one", sessionWindows.Session.Name);
        var newClient = sessionWindows.AddNewWindow();
        ShowWindow(sessionWindows, newClient, (window, screens) =>
        {
            if (ignoresPlacement)
                return WindowPlacementResolver.Default(screens, (window.Width, window.Height));
            if (placeNewWindow?.Invoke(screens) is { } placement)
                return placement;
            return new WindowPlacementStore(newClient.Preferences, sessionWindows.ClientPreferences).TryGetLastPlacement(out var lastPlacement)
                ? WindowPlacementResolver.FitToScreens(lastPlacement, screens)
                : null;
        }, null);
    }

    /// <summary>
    /// Creates, places and shows a window for <paramref name="client"/>
    /// </summary>
    /// <param name="placeWindow">Where the window opens; returns <c>null</c> for the default placement, ie. centered on the primary screen at the default size</param>
    /// <param name="history">Where the window browses to, with its back and forward entries; <c>null</c> for its stored location, or the home folder</param>
    private void ShowWindow(SessionWindows sessionWindows, SessionWindow client, Func<Window, IReadOnlyList<ScreenInfo>, WindowPlacement?> placeWindow, NavigationHistory? history)
    {
        var session = sessionWindows.Session;
        // Created on the UI thread, so the browser raises its events there
        var hosted = new HostedWindow(this, sessionWindows, client,
            hostedWindow => new FacetBrowserWidgetViewModel(_graph, _casingResolver, _dispatcher, sessionWindows.ClientPreferences, _appearance, _actionResolver, _assetProvider, _loggerFactory,
                [_appearancePreferences, hostedWindow.LayoutPreferences], hostedWindow, hostedWindow),
            _loggerFactory);
        var window = hosted.Window;
        window.Title = session.Name == UserSessionCatalog.DefaultSessionName ? "Cellini" : $"Cellini - {session.DisplayName}";

        var screens = WindowPlacementTracker.DescribeScreens(window);
        _logger.LogDebug("Screens: {Screens}", screens);
        var placement = placeWindow(window, screens);
        if (placement is null)
            _logger.LogDebug("Window {WindowId} has no placement, using the default one", client.Id);
        placement ??= WindowPlacementResolver.Default(screens, (window.Width, window.Height));
        hosted.PlacementTracker.Apply(placement, screens);

        window.Activated += (_, _) =>
        {
            _logger.LogTrace("Window {WindowId} of session {SessionName} was activated", client.Id, session.Name);
            // Temporary sessions never become the last session
            if (!session.IsTemporary && !session.IsReadOnly)
                _runtimePreferences.App.Set(RuntimePreferences.LastSessionKey, session.Name);
        };
        window.Closed += (_, _) => HandleWindowClosed(hosted);
        _windows.Add(hosted);
        window.Show();

        if (history is null)
        {
            if (!BrowserLocationTracker.TryGetStoredLocation(client.Preferences, out var location))
                location = HomePath;
            history = new NavigationHistory([], location, []);
        }
        _logger.LogInformation("Opened window {WindowId} of session {SessionName} at {Placement}, showing {Path}", client.Id, session.Name, placement, history.Current);
        _ = hosted.ViewModel.Browser.RestoreHistoryAsync(history);
    }

    /// <summary>
    /// Closes all windows of <paramref name="sessionWindows"/> and the session, keeping its windows
    /// </summary>
    private void CloseSession(SessionWindows sessionWindows)
    {
        _logger.LogInformation("Closing session {SessionName} with all its windows", sessionWindows.Session.Name);
        _closingSessions.Add(sessionWindows);
        foreach (var hosted in _windows.Where(hosted => hosted.SessionWindows == sessionWindows).ToList())
            hosted.Window.Close();
        sessionWindows.Close();
        _closingSessions.Remove(sessionWindows);
        _openSessions.Remove(sessionWindows);
    }

    private static readonly NodePath HomePath = VFSPath.TryFromNativePath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), out var path)
        ? VFSNodePaths.ToNodePath(path)
        : NodePath.Root;

    private static void CopyPreferences(IUserPreferences source, IUserPreferences target)
    {
        foreach (var key in source.GetKeys())
        {
            if (source.TryGetValue<System.Text.Json.Nodes.JsonNode>(key, out var value))
                target.SetValue(key, value);
        }
    }

    private void HandleWindowClosed(HostedWindow hosted)
    {
        _logger.LogInformation("Closed window {WindowId} of session {SessionName}", hosted.Client.Id, hosted.Session.Name);
        _windows.Remove(hosted);
        hosted.Dispose();
        var sessionWindows = hosted.SessionWindows;
        if (_closingSessions.Contains(sessionWindows))
            return; // The whole session closes, keeping all its windows
        if (sessionWindows.RemoveClosedWindow(hosted.Client))
            _openSessions.Remove(sessionWindows);
    }

    private void HandleShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        // The windows close one by one now; keep them all, as when a session closes at once
        _logger.LogInformation("Shutdown requested, keeping the windows of {SessionCount} open sessions", _openSessions.Count);
        foreach (var sessionWindows in _openSessions)
            _closingSessions.Add(sessionWindows);
    }

    private void HandleExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        _logger.LogDebug("Closing {SessionCount} open sessions with {WindowCount} windows on exit", _openSessions.Count, _windows.Count);
        foreach (var hosted in _windows.ToList())
            hosted.Dispose();
        _windows.Clear();
        foreach (var sessionWindows in _openSessions)
            sessionWindows.Close();
        _openSessions.Clear();
        _closingSessions.Clear();
        _appearancePreferences.Dispose();
    }

    private readonly INodeActionResolver _actionResolver;
    private readonly IAssetProvider _assetProvider;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<SessionWindowHost> _logger;
    private readonly ILogger<SessionWindows> _sessionWindowsLogger;
    private readonly IUserSessionCatalog _catalog;
    private readonly RuntimePreferences _runtimePreferences;
    private readonly UserPreferencesScope _appearancePreferences;
    private readonly AvaloniaUIDispatcher _dispatcher = new();
    private readonly AppearanceSettings _appearance;
    private readonly INodeGraph _graph;
    private readonly INodePathCasingResolver _casingResolver;
    private readonly List<SessionWindows> _openSessions = [];
    private readonly HashSet<SessionWindows> _closingSessions = [];
    private readonly List<HostedWindow> _windows = [];
}
