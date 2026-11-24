using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Cellini.GUILib.Windowing;
using Microsoft.Extensions.Logging;

namespace Cellini.AvaloniaUI.Windowing;

/// <summary>
/// Stores where a window is in its <see cref="WindowPlacementStore"/> whenever it was moved, resized, maximized or restored,
/// and places windows from stored placements.
/// </summary>
/// <remarks>
/// Saves once the window rested for a moment, and when it closes. Minimizing is not stored.
/// The bounds stored for a maximized window are those it had before, so it returns there when restored.
/// </remarks>
public sealed class WindowPlacementTracker : IDisposable
{
    public WindowPlacementTracker(Window window, WindowPlacementStore store, ILogger<WindowPlacementTracker> logger)
    {
        _window = window;
        _store = store;
        _logger = logger;
        _saveTimer = new DispatcherTimer { Interval = SaveDelay };
        _saveTimer.Tick += HandleSaveTimerTick;

        window.PositionChanged += HandleWindowChanged;
        window.Resized += HandleWindowChanged;
        window.PropertyChanged += HandleWindowPropertyChanged;
        window.Closing += HandleWindowClosing;
    }

    public void Dispose()
    {
        _saveTimer.Stop();
        _window.Opened -= HandleWindowOpenedToMaximize;
        _window.PositionChanged -= HandleWindowChanged;
        _window.Resized -= HandleWindowChanged;
        _window.PropertyChanged -= HandleWindowPropertyChanged;
        _window.Closing -= HandleWindowClosing;
    }

    /// <returns>Where the window is now, as it would be stored; <c>null</c> if it was never shown normally or is minimized</returns>
    public WindowPlacement? CapturePlacement()
    {
        CaptureNormalBounds();
        if (_normalBounds is not { } bounds || _window.WindowState is WindowState.Minimized or WindowState.FullScreen)
            return null;
        var screen = _window.Screens.ScreenFromWindow(_window);
        return new WindowPlacement(
            bounds,
            _window.WindowState == WindowState.Maximized,
            screen?.DisplayName,
            screen is null ? null : ToScreenArea(screen.Bounds));
    }

    /// <summary>
    /// Describes the screens <paramref name="window"/> can be placed on
    /// </summary>
    public static IReadOnlyList<ScreenInfo> DescribeScreens(Window window)
        => window.Screens.All.Select(screen => new ScreenInfo(screen.DisplayName, ToScreenArea(screen.Bounds), ToScreenArea(screen.WorkingArea), screen.Scaling, screen.IsPrimary)).ToList();

    /// <summary>
    /// Places the window before it is shown. Its content size is converted with the scaling of the screen it lands on.
    /// </summary>
    /// <remarks>
    /// A maximized placement opens at its normal bounds first and maximizes once shown.
    /// Maximizing before showing leaves the platform without normal bounds, so restoring would keep the maximized size,
    /// see docs/AvaloniaQuirks.md.
    /// </remarks>
    public void Apply(WindowPlacement placement, IReadOnlyList<ScreenInfo> screens)
    {
        _window.WindowStartupLocation = WindowStartupLocation.Manual;
        var bounds = placement.Bounds;
        var scaling = WindowPlacementResolver.FindScreenOf(bounds, screens)?.Scaling ?? 1;
        _window.Position = new PixelPoint(bounds.X, bounds.Y);
        _window.Width = bounds.Width / scaling;
        _window.Height = bounds.Height / scaling;
        _normalBounds = bounds;
        _logger.LogDebug("Placing a window at {Bounds} with scaling {Scaling}, maximized {IsMaximized}", bounds, scaling, placement.IsMaximized);
        if (placement.IsMaximized)
            _window.Opened += HandleWindowOpenedToMaximize;
    }

    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    private static ScreenArea ToScreenArea(PixelRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);

    private void HandleWindowChanged(object? sender, EventArgs e) => RestartSaveTimer();

    private void HandleWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty)
            RestartSaveTimer();
    }

    private void HandleWindowOpenedToMaximize(object? sender, EventArgs e)
    {
        _window.Opened -= HandleWindowOpenedToMaximize;
        _logger.LogDebug("Maximizing the window, as it was shown");
        _window.WindowState = WindowState.Maximized;
    }

    private void HandleWindowClosing(object? sender, WindowClosingEventArgs e) => Save();

    private void HandleSaveTimerTick(object? sender, EventArgs e) => Save();

    private void RestartSaveTimer()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>
    /// Takes the window's bounds as its normal bounds, if it is shown normally.
    /// </summary>
    /// <remarks>
    /// Only called once the window rested, or when it closes: while maximizing, the window reports its maximized size
    /// before its <see cref="Window.WindowState"/> changes, so taking bounds on every change would store the maximized size as normal.
    /// </remarks>
    private void CaptureNormalBounds()
    {
        if (_window.WindowState != WindowState.Normal || !_window.IsVisible)
            return;
        var scaling = _window.Screens.ScreenFromWindow(_window)?.Scaling ?? _window.DesktopScaling;
        _normalBounds = new ScreenArea(
            _window.Position.X,
            _window.Position.Y,
            (int)Math.Round(_window.ClientSize.Width * scaling),
            (int)Math.Round(_window.ClientSize.Height * scaling));
    }

    private void Save()
    {
        _saveTimer.Stop();
        if (CapturePlacement() is { } placement)
        {
            _logger.LogDebug("Storing the window placement {Placement}", placement);
            _store.Save(placement);
        }
        else
            _logger.LogTrace("Not storing the window placement, as the window is minimized or was never shown normally");
    }

    private readonly Window _window;
    private readonly WindowPlacementStore _store;
    private readonly ILogger<WindowPlacementTracker> _logger;
    private readonly DispatcherTimer _saveTimer;
    private ScreenArea? _normalBounds;
}
