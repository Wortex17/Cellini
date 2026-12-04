using Avalonia.Controls;
using Avalonia.Input;
using Cellini.Client.AvlGui.Threading;
using Cellini.Client.AvlGui.Widgets;
using Cellini.Core.Assets;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.Sessions;
using Cellini.Core.VFS;
using Cellini.UI.Sessions;
using Cellini.UI.Widgets.LocationBar;
using Cellini.Testkit.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Client.AvlGui.Tests.Widgets;

/// <summary>
/// Browses temporary folders on disk with the real VFS
/// </summary>
public sealed class LocationBarWidgetTests : IDisposable
{
    public LocationBarWidgetTests()
    {
        _folder = Directory.CreateTempSubdirectory("cellini-tests-");
        Directory.CreateDirectory(Path.Combine(_folder.FullName, "alpha"));
        Directory.CreateDirectory(Path.Combine(_folder.FullName, "beta"));
    }

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public Task BackHistoryMenu_ClickGoesBackAndMiddleClickOpensNewWindow() => Headless.Run(async () =>
    {
        using var host = TestHosts.CreateBuilder().Build();
        var graph = host.Services.GetRequiredService<INodeGraph>();
        var casingResolver = host.Services.GetRequiredService<INodePathCasingResolver>();
        // The graph is strict about casing, and the temp folder may be given in another casing than the actual one
        Assert.True(VFSPath.TryFromNativePath(_folder.FullName, out var folderPath));
        _folderPath = await casingResolver.ResolveCasingAsync(VFSNodePaths.ToNodePath(folderPath));
        using var browser = new FacetBrowser(graph, NullLogger<FacetBrowser>.Instance);
        var commands = new RecordingCommands();
        using var viewModel = new LocationBarViewModel(browser, casingResolver, host.Services.GetRequiredService<IAssetProvider>(), new AvaloniaUIDispatcher(), NullLogger<LocationBarViewModel>.Instance, commands);
        var widget = new LocationBarWidget { DataContext = viewModel };
        var window = Headless.Show(widget, height: 300);
        await browser.NavigateAsync(PathOf(""));
        await browser.NavigateAsync(PathOf("alpha"));
        await browser.NavigateAsync(PathOf("beta"));
        Headless.Pump();

        var backButton = widget.FindVisible<Button>()[0];
        Headless.Click(backButton, MouseButton.Right);
        var entries = FindMenuItems(backButton);
        Assert.Equal(["alpha", _folder.Name], entries.Select(entry => entry.Header));

        Headless.Click(entries[1], MouseButton.Middle);
        var history = Assert.Single(commands.OpenedHistories);
        Assert.Empty(FindMenuItems(backButton));
        Assert.Equal(PathOf(""), history.Current);
        Assert.Equal([PathOf("alpha"), PathOf("beta")], history.Forward);
        Assert.Equal(PathOf("beta"), browser.LocationPath);

        Headless.Click(backButton, MouseButton.Right);
        Headless.Click(FindMenuItems(backButton)[1], MouseButton.Left);
        Assert.True(await Headless.WaitUntilAsync(() => browser.LocationPath == PathOf("") && !browser.IsMaterializingLocation));
        Assert.Equal([PathOf("alpha"), PathOf("beta")], browser.CaptureHistory()!.Forward);
        window.Close();
    });

    private NodePath PathOf(string relativePath) => relativePath.Length == 0 ? _folderPath! : _folderPath!.Append(relativePath);

    /// <returns>The entries of the open context menu of <paramref name="button"/>, empty if it is closed</returns>
    private static List<MenuItem> FindMenuItems(Button button)
    {
        if (button.ContextFlyout is not MenuFlyout { IsOpen: true })
            return [];
        // Popups are shown within the window, see Headless.BuildAvaloniaApp
        return TopLevel.GetTopLevel(button)!.FindVisible<MenuItem>();
    }

    private sealed class RecordingCommands : IWindowSessionCommands
    {
        public UserSession Session => throw new NotSupportedException();

        public List<NavigationHistory> OpenedHistories { get; } = [];

        public IReadOnlyList<string> GetSessionNames() => [];

        public void OpenNewWindow(NavigationHistory? history = null) => OpenedHistories.Add(history ?? throw new ArgumentNullException(nameof(history)));

        public void SwitchSession(UserSessionSelector selector) { }

        public void OpenSession(UserSessionSelector selector) { }
    }

    private readonly DirectoryInfo _folder;
    private NodePath? _folderPath;
}
