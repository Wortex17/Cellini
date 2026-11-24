using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Cellini.AvaloniaUI.Threading;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Sessions;
using Cellini.GUILib.Widgets;
using Cellini.GUILib.Windowing;

namespace Cellini.AvaloniaUI.Windowing;

/// <summary>
/// Shows the windows of the open sessions of the desktop app: restores them, opens new ones, switches sessions and keeps the sessions' windows when they close.
/// </summary>
/// <remarks>
/// Several sessions may be open at once. Which windows a session keeps is decided by its <see cref="SessionWindows"/>.
/// When the app shuts down, eg. on log off, all open windows are kept. The app quits once no window is open anymore.
/// Use from the UI thread. See docs/SessionsDesign.md.
/// </remarks>
public sealed class SessionWindowHost
{
    public SessionWindowHost(IClassicDesktopStyleApplicationLifetime desktop, ISessionCatalog catalog, SessionSettings sessionSettings,
        IUserPreferences appPreferences, AppearanceSettings appearance, INodeStore store)
    {
        _catalog = catalog;
        _sessionSettings = sessionSettings;
        _appPreferences = appPreferences;
        _appearance = appearance;
        _store = store;
        desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;
        desktop.ShutdownRequested += HandleShutdownRequested;
        desktop.Exit += HandleExit;
    }

    /// <summary>
    /// Opens the first session as <paramref name="options"/> say: the windows given by <c>--window</c>, or the session's stored windows.
    /// </summary>
    /// <returns><c>false</c> with a message if the session is open in another process</returns>
    public bool TryOpenStartSession(Session session, LaunchOptions options, out string? error)
    {
        if (!SessionWindows.TryOpen(session, out var sessionWindows, out error))
            return false;
        _openSessions.Add(sessionWindows);

        if (options.Windows.Count > 0)
        {
            // The command line replaces the session's windows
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
    /// Opens a copy of <paramref name="source"/> in its session, cascaded from it
    /// </summary>
    internal void OpenNewWindow(HostedWindow source)
    {
        if (!source.SessionWindows.IsOpen)
            return;
        var client = source.SessionWindows.AddNewWindow();
        CopyPreferences(source.Client.Preferences, client.Preferences);
        var sourcePlacement = source.PlacementTracker.CapturePlacement();
        ShowWindow(source.SessionWindows, client, (_, screens) => sourcePlacement is null ? null : WindowPlacementResolver.Cascade(sourcePlacement, 1, screens), source.ViewModel.Browser.LocationPath);
    }

    /// <summary>
    /// Opens the session <paramref name="selector"/> picks in place of <paramref name="source"/>'s session, which closes and keeps its windows
    /// </summary>
    internal void SwitchSession(HostedWindow source, SessionSelector selector)
    {
        var target = _catalog.Open(selector, _sessionSettings.LastSessionName);
        if (target == source.Session)
            return;
        // A session without stored windows opens where the window was, as it replaces it
        if (!TryActivateOrOpen(target, source.PlacementTracker.CapturePlacement(), cascadeSteps: 0))
            return;
        CloseSession(source.SessionWindows);
    }

    /// <summary>
    /// Opens the session <paramref name="selector"/> picks next to the open ones
    /// </summary>
    internal void OpenSession(HostedWindow source, SessionSelector selector)
    {
        var target = _catalog.Open(selector, _sessionSettings.LastSessionName);
        TryActivateOrOpen(target, source.PlacementTracker.CapturePlacement(), cascadeSteps: 1);
    }

    /// <summary>
    /// Brings the windows of <paramref name="session"/> to the front if it is open, otherwise opens it
    /// </summary>
    /// <param name="fallbackPlacement">Where a session without stored windows opens its window, cascaded by <paramref name="cascadeSteps"/></param>
    private bool TryActivateOrOpen(Session session, WindowPlacement? fallbackPlacement, int cascadeSteps)
    {
        if (_openSessions.FirstOrDefault(open => open.Session == session) is { } openSession)
        {
            foreach (var hosted in _windows.Where(hosted => hosted.SessionWindows == openSession))
                hosted.Window.Activate();
            return true;
        }
        if (!SessionWindows.TryOpen(session, out var sessionWindows, out var error))
        {
            Trace.TraceWarning(error);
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
                var store = new WindowPlacementStore(client.Preferences, sessionWindows.Session.Preferences);
                return store.TryGetWindowPlacement(out var placement) || store.TryGetLastPlacement(out placement)
                    ? WindowPlacementResolver.FitToScreens(placement, screens)
                    : null;
            }, null);
        }
        if (restored.Count > 0)
            return;

        var newClient = sessionWindows.AddNewWindow();
        ShowWindow(sessionWindows, newClient, (window, screens) =>
        {
            if (ignoresPlacement)
                return WindowPlacementResolver.Default(screens, (window.Width, window.Height));
            if (placeNewWindow?.Invoke(screens) is { } placement)
                return placement;
            return new WindowPlacementStore(newClient.Preferences, sessionWindows.Session.Preferences).TryGetLastPlacement(out var lastPlacement)
                ? WindowPlacementResolver.FitToScreens(lastPlacement, screens)
                : null;
        }, null);
    }

    /// <summary>
    /// Creates, places and shows a window for <paramref name="client"/>
    /// </summary>
    /// <param name="placeWindow">Where the window opens; returns <c>null</c> for the default placement, ie. centered on the primary screen at the default size</param>
    /// <param name="location">Where the window browses to; <c>null</c> for its stored location, or the home folder</param>
    private void ShowWindow(SessionWindows sessionWindows, SessionWindow client, Func<Window, IReadOnlyList<ScreenInfo>, WindowPlacement?> placeWindow, NodePath? location)
    {
        var session = sessionWindows.Session;
        // Created on the UI thread, so the browser raises its events there
        var hosted = new HostedWindow(this, sessionWindows, client,
            commands => new FacetBrowserWidgetViewModel(_store, new AvaloniaUIDispatcher(), session.Preferences, _appearance, _appPreferences, commands));
        var window = hosted.Window;
        window.Title = session.Name == SessionNames.Default ? "Cellini" : $"Cellini - {session.DisplayName}";

        var screens = WindowPlacementTracker.DescribeScreens(window);
        var placement = placeWindow(window, screens) ?? WindowPlacementResolver.Default(screens, (window.Width, window.Height));
        hosted.PlacementTracker.Apply(placement, screens);

        window.Activated += (_, _) => _sessionSettings.MarkAsLast(session);
        window.Closed += (_, _) => HandleWindowClosed(hosted);
        _windows.Add(hosted);
        window.Show();

        if (location is null && !BrowserLocationTracker.TryGetStoredLocation(client.Preferences, out location))
            location = HomePath;
        _ = hosted.ViewModel.NavigateAsync(location);
    }

    /// <summary>
    /// Closes all windows of <paramref name="sessionWindows"/> and the session, keeping its windows
    /// </summary>
    private void CloseSession(SessionWindows sessionWindows)
    {
        _closingSessions.Add(sessionWindows);
        foreach (var hosted in _windows.Where(hosted => hosted.SessionWindows == sessionWindows).ToList())
            hosted.Window.Close();
        sessionWindows.Close();
        _closingSessions.Remove(sessionWindows);
        _openSessions.Remove(sessionWindows);
    }

    private static readonly NodePath HomePath = VFSPaths.TryFromNativePath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), out var path) ? path : VFSPaths.RootPath;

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
        foreach (var sessionWindows in _openSessions)
            _closingSessions.Add(sessionWindows);
    }

    private void HandleExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        foreach (var hosted in _windows.ToList())
            hosted.Dispose();
        _windows.Clear();
        foreach (var sessionWindows in _openSessions)
            sessionWindows.Close();
        _openSessions.Clear();
        _closingSessions.Clear();
    }

    private readonly ISessionCatalog _catalog;
    private readonly SessionSettings _sessionSettings;
    private readonly IUserPreferences _appPreferences;
    private readonly AppearanceSettings _appearance;
    private readonly INodeStore _store;
    private readonly List<SessionWindows> _openSessions = [];
    private readonly HashSet<SessionWindows> _closingSessions = [];
    private readonly List<HostedWindow> _windows = [];
}
