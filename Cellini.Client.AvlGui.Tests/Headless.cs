using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cellini.Client.AvlGui;
using Cellini.Client.AvlGui.Tests;

[assembly: AvaloniaTestApplication(typeof(Headless))]

namespace Cellini.Client.AvlGui.Tests;

/// <summary>
/// Runs tests on Avalonia's headless platform, with the app's styles and resources, and drives windows like a user.
/// </summary>
/// <remarks>
/// Avalonia's xUnit integration needs xUnit v3, so tests use the headless session directly: <c>public Task Test() => Headless.Run(() => ...)</c>,
/// or <c>Headless.Run(async () => ...)</c> for tests that wait for the app.
/// Nothing is drawn, as tests check state and layout, not pixels; use the snapshot tool to look at the GUI.
/// </remarks>
public static class Headless
{
    /// <summary>
    /// Used by the headless session to start the app, see <see cref="AvaloniaTestApplicationAttribute"/>
    /// </summary>
    /// <remarks>Popups, eg. menus and flyouts, are shown within their window, so tests find and click them there.</remarks>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions { OverlayPopups = true });

    /// <summary>
    /// Runs <paramref name="test"/> on the UI thread of the headless app
    /// </summary>
    public static Task Run(Action test) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(Headless).Assembly).Dispatch(test, CancellationToken.None);

    /// <summary>
    /// Shows <paramref name="content"/> in a new window of the given size and lays it out
    /// </summary>
    public static Window Show(Control content, double width = 800, double height = 600)
    {
        var window = new Window { Content = content, Width = width, Height = height };
        window.Show();
        Pump();
        return window;
    }

    /// <summary>
    /// Runs the asynchronous <paramref name="test"/> on the UI thread of the headless app. While it awaits, the app runs as usual, timers included.
    /// </summary>
    public static Task Run(Func<Task> test) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(Headless).Assembly).Dispatch(async () =>
    {
        await test();
        return true;
    }, CancellationToken.None);

    /// <summary>
    /// Lets the app run until <paramref name="condition"/> holds or <paramref name="timeout"/> passed
    /// </summary>
    /// <remarks>Use this to wait for timers, eg. delayed saves: they only fire while the test awaits, not while it blocks the UI thread.</remarks>
    /// <returns>Whether the condition held</returns>
    public static async Task<bool> WaitUntilAsync(Func<bool> condition, TimeSpan? timeout = null)
    {
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            Pump();
            if (condition())
                return true;
            if (stopwatch.Elapsed >= (timeout ?? DefaultTimeout))
                return false;
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// Lets the app run for <paramref name="duration"/>
    /// </summary>
    public static Task WaitAsync(TimeSpan duration) => WaitUntilAsync(() => false, duration);

    /// <summary>
    /// Runs the UI jobs that are due and renders, so layout is up to date
    /// </summary>
    public static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Clicks the middle of <paramref name="control"/> with the left mouse button
    /// </summary>
    public static void Click(this Window window, Control control) => Click(control, MouseButton.Left);

    /// <summary>
    /// Clicks the middle of <paramref name="control"/> with <paramref name="button"/>, also within a popup, eg. a menu entry
    /// </summary>
    public static void Click(Control control, MouseButton button)
    {
        var topLevel = TopLevel.GetTopLevel(control) ?? throw new InvalidOperationException($"{control} is not shown.");
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), topLevel)!.Value;
        topLevel.MouseMove(center);
        topLevel.MouseDown(center, button);
        topLevel.MouseUp(center, button);
        Pump();
    }

    /// <summary>
    /// Presses and releases <paramref name="key"/> without modifiers
    /// </summary>
    public static void Press(this Window window, Key key, PhysicalKey physicalKey)
    {
        window.KeyPress(key, RawInputModifiers.None, physicalKey, null);
        window.KeyRelease(key, RawInputModifiers.None, physicalKey, null);
        Pump();
    }

    /// <returns>The visible descendants of type <typeparamref name="T"/> of <paramref name="visual"/>, top to bottom, then left to right</returns>
    public static List<T> FindVisible<T>(this Visual visual) where T : Visual
        => visual.GetVisualDescendants().OfType<T>()
            .Where(descendant => descendant.IsEffectivelyVisible)
            .OrderBy(descendant => descendant.TranslatePoint(default, visual)?.Y)
            .ThenBy(descendant => descendant.TranslatePoint(default, visual)?.X)
            .ToList();

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);
}
