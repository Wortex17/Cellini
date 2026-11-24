using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cellini.AvaloniaUI;
using Cellini.AvaloniaUI.Threading;
using Cellini.Core.Actions;
using Cellini.Core.Store;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Threading;
using Cellini.GUILib.Widgets;
using Cellini.Testkit.Perf;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.AvaloniaPerfCheck;

/// <summary>
/// Creates <see cref="AvaloniaPerfClient"/>s: a <see cref="MainWindow"/> per scenario run, with preferences in memory, like the snapshot tool
/// </summary>
/// <param name="isHeadless">Whether Avalonia runs on its headless platform, which lays out but draws nothing; otherwise windows show on the desktop</param>
internal sealed class AvaloniaPerfClientFactory(bool isHeadless) : IPerfClientFactory
{
    public string ClientName => isHeadless ? "avalonia-headless" : "avalonia-window";

    public IUIDispatcher Dispatcher { get; } = new AvaloniaUIDispatcher();

    public async Task<IPerfClient> CreateAsync(INodeStore store)
    {
        var client = new AvaloniaPerfClient(store, Dispatcher, isHeadless);
        await client.ShowAsync();
        return client;
    }
}

/// <summary>
/// The Avalonia main window as perf scenarios drive it
/// </summary>
internal sealed class AvaloniaPerfClient : IPerfClient
{
    public FacetBrowserWidgetViewModel Browser { get; }

    public AvaloniaPerfClient(INodeStore store, IUIDispatcher dispatcher, bool isHeadless)
    {
        _isHeadless = isHeadless;
        // Preferences stay in memory, so the user's own files are neither read nor changed
        _preferences = new UserPreferences();
        _appearance = new AppearanceSettings(_preferences);
        // Browsing actions only, so no check opens files or Explorer windows
        Browser = new FacetBrowserWidgetViewModel(store, dispatcher, _preferences, _appearance, NodeActionResolvers.CreateDefault(NullLoggerFactory.Instance, null), NullLoggerFactory.Instance);
        _window = new MainWindow
        {
            DataContext = Browser,
            Width = WindowWidth,
            Height = WindowHeight,
            Title = "Cellini perf check",
            // Keeps the focus where the user works while the check runs
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
    }

    public async Task ShowAsync()
    {
        _window.Show();
        await RenderAsync();
        await RenderAsync();
    }

    public async Task RenderAsync()
    {
        if (_isHeadless)
        {
            // The headless platform renders only when told to; layout runs with the render pass
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        else
        {
            var frame = new TaskCompletionSource();
            _window.RequestAnimationFrame(_ => frame.TrySetResult());
            await frame.Task;
        }
        // Lets everything of higher priority run first, layout and render included
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }

    public async Task ScrollFolderContentToEndAsync()
    {
        var items = Browser.FolderContent.Items;
        if (items.Count > 0)
            ScrollIntoView(items[^1]);
        await RenderAsync();
    }

    public async Task ScrollFolderContentToStartAsync()
    {
        var items = Browser.FolderContent.Items;
        if (items.Count > 0)
            ScrollIntoView(items[0]);
        await RenderAsync();
    }

    public void SelectAllFolderContent()
    {
        if (FindShownFolderContentView() is DataGrid grid)
            grid.SelectAll();
        else if (FindShownFolderContentView() is ListBox listBox)
            listBox.SelectAll();
    }

    public int CountRealizedFolderContentItems() => FindShownFolderContentView() switch
    {
        DataGrid grid => grid.GetVisualDescendants().OfType<DataGridRow>().Count(),
        ListBox listBox => listBox.GetVisualDescendants().OfType<ListBoxItem>().Count(),
        _ => 0,
    };

    public int CountRealizedFolderTreeItems() => _window.GetVisualDescendants().OfType<TreeViewItem>().Count();

    public IPerfFrameRecording? StartFrameRecording() => _isHeadless ? null : new FrameRecording(_window);

    public void Dispose()
    {
        _window.Close();
        Browser.Dispose();
        _appearance.Dispose();
    }

    private void ScrollIntoView(object item)
    {
        if (FindShownFolderContentView() is DataGrid grid)
            grid.ScrollIntoView(item, null);
        else if (FindShownFolderContentView() is ListBox listBox)
            listBox.ScrollIntoView(item);
    }

    /// <returns>The data grid of the details view or the list of the icons view, whichever is shown</returns>
    private Control? FindShownFolderContentView()
    {
        return _window.GetVisualDescendants()
            .OfType<Control>()
            .FirstOrDefault(control => control is DataGrid or ListBox && control.Name is "DetailsGrid" or "IconsList" && control.IsEffectivelyVisible);
    }

    /// <summary>
    /// Requests every frame and records the time between them
    /// </summary>
    /// <remarks>Also counts the time from the start to the first frame and from the last frame to the stop, so a step that blocks every frame still shows.</remarks>
    private sealed class FrameRecording : IPerfFrameRecording
    {
        public FrameRecording(TopLevel topLevel)
        {
            _topLevel = topLevel;
            _lastFrameTimestamp = Stopwatch.GetTimestamp();
            _topLevel.RequestAnimationFrame(HandleFrame);
        }

        public PerfFrameStats Stop()
        {
            _isStopped = true;
            RecordFrameEnd(Stopwatch.GetTimestamp());
            return new PerfFrameStats(_frameCount, _longestFrame);
        }

        private void HandleFrame(TimeSpan time)
        {
            if (_isStopped)
                return;
            RecordFrameEnd(Stopwatch.GetTimestamp());
            _frameCount++;
            _topLevel.RequestAnimationFrame(HandleFrame);
        }

        private void RecordFrameEnd(long timestamp)
        {
            var frame = Stopwatch.GetElapsedTime(_lastFrameTimestamp, timestamp);
            if (frame > _longestFrame)
                _longestFrame = frame;
            _lastFrameTimestamp = timestamp;
        }

        private readonly TopLevel _topLevel;
        private bool _isStopped;
        private int _frameCount;
        private long _lastFrameTimestamp;
        private TimeSpan _longestFrame;
    }

    private const double WindowWidth = 1200;
    private const double WindowHeight = 800;

    private readonly bool _isHeadless;
    private readonly UserPreferences _preferences;
    private readonly AppearanceSettings _appearance;
    private readonly MainWindow _window;
}
