using Cellini.Core.Actions;
using Cellini.Core.Desktop;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;
using static Cellini.Core.Tests.VFS.VirtualFileSystemTests;

namespace Cellini.Core.Tests.Actions;

public class NodeActionProviderTests
{
    [Fact]
    public async Task Browsing_SingleFolder_EntersIt()
    {
        using var nodes = new NodeActionTestNodes("a/", "a/b/", "a/c.txt");
        using var browser = await nodes.CreateBrowserAtAsync("a");
        var provider = new BrowsingNodeActionProvider(NullLogger<BrowsingNodeActionProvider>.Instance);

        var actions = await provider.GetActionsAsync([await nodes.GetAsync("a/b"), await nodes.GetAsync("a/c.txt")], new NodeActionContext(browser, null), CancellationToken.None);
        var enter = Assert.Single(actions);
        await enter.ExecuteAsync();

        Assert.Equal(NodeActionIds.Enter, enter.Id);
        Assert.True(enter.IsDefault);
        Assert.Equal(FolderPath("a/b"), browser.LocationPath);
    }

    [Fact]
    public async Task Browsing_SeveralFolders_OpensNewBrowsersAfterAsking()
    {
        using var nodes = new NodeActionTestNodes("a/", "a/b/", "a/c/");
        using var browser = await nodes.CreateBrowserAtAsync("a");
        var host = new RecordingFacetBrowserHost();
        var provider = new BrowsingNodeActionProvider(NullLogger<BrowsingNodeActionProvider>.Instance);

        var actions = await provider.GetActionsAsync([await nodes.GetAsync("a/b"), await nodes.GetAsync("a/c")], new NodeActionContext(browser, host), CancellationToken.None);
        var open = Assert.Single(actions);
        await open.ExecuteAsync();

        Assert.Equal(NodeActionIds.OpenInNewBrowsers, open.Id);
        Assert.NotNull(open.ConfirmationQuestion);
        Assert.Equal([FolderPath("a/b"), FolderPath("a/c")], host.OpenedLocations);
        Assert.Equal(FolderPath("a"), browser.LocationPath);
    }

    [Fact]
    public async Task Browsing_SeveralFoldersWithoutHost_OffersNothing()
    {
        using var nodes = new NodeActionTestNodes("a/", "a/b/", "a/c/");
        using var browser = await nodes.CreateBrowserAtAsync("a");
        var provider = new BrowsingNodeActionProvider(NullLogger<BrowsingNodeActionProvider>.Instance);

        var actions = await provider.GetActionsAsync([await nodes.GetAsync("a/b"), await nodes.GetAsync("a/c")], new NodeActionContext(browser, null), CancellationToken.None);

        Assert.Empty(actions);
    }

    [Fact]
    public async Task Browsing_LeavesOutTheLocation()
    {
        using var nodes = new NodeActionTestNodes("a/");
        using var browser = await nodes.CreateBrowserAtAsync("a");
        var provider = new BrowsingNodeActionProvider(NullLogger<BrowsingNodeActionProvider>.Instance);

        var actions = await provider.GetActionsAsync([browser.LocationNode!], new NodeActionContext(browser, new RecordingFacetBrowserHost()), CancellationToken.None);

        Assert.Empty(actions);
    }

    [Fact]
    public async Task DesktopShell_OpensFilesAndRevealsAll()
    {
        using var nodes = new NodeActionTestNodes("a/", "a/b/", "a/c.txt", "a/d.txt");
        var shell = new RecordingDesktopShell();
        var provider = new DesktopShellNodeActionProvider(shell);

        var actions = await provider.GetActionsAsync([await nodes.GetAsync("a/b"), await nodes.GetAsync("a/c.txt"), await nodes.GetAsync("a/d.txt")], NodeActionContext.Empty, CancellationToken.None);
        foreach (var action in actions)
            await action.ExecuteAsync();

        Assert.Equal([NodeActionIds.OpenWithDefaultApplication, NodeActionIds.Reveal], actions.Select(action => action.Id));
        Assert.Equal("Open with Test Editor", actions[0].Label);
        Assert.Equal("Open with", actions[0].LabelBeforeTarget);
        Assert.Equal(new NodeActionTarget("Test Editor", RecordingDesktopShell.EditorIcon), actions[0].Target);
        Assert.True(actions[0].IsDefault);
        Assert.False(actions[1].IsDefault);
        Assert.Equal([[NativePath("a/c.txt"), NativePath("a/d.txt")]], shell.OpenedPaths);
        Assert.Equal([[NativePath("a/b"), NativePath("a/c.txt"), NativePath("a/d.txt")]], shell.RevealedPaths);
    }

    [Fact]
    public async Task DesktopShell_FilesOfSeveralApplications_ListsThem()
    {
        using var nodes = new NodeActionTestNodes("a.txt", "b.png");
        var provider = new DesktopShellNodeActionProvider(new RecordingDesktopShell());

        var actions = await provider.GetActionsAsync([await nodes.GetAsync("a.txt"), await nodes.GetAsync("b.png")], NodeActionContext.Empty, CancellationToken.None);

        Assert.Equal("Open", actions[0].Label);
        Assert.Null(actions[0].Target);
        Assert.Equal("Test Editor, Test Viewer", actions[0].Detail);
    }

    [Fact]
    public async Task DesktopShell_RootCannotBeRevealed()
    {
        using var nodes = new NodeActionTestNodes();
        var provider = new DesktopShellNodeActionProvider(new RecordingDesktopShell());

        var actions = await provider.GetActionsAsync([nodes.Store.RootNode], NodeActionContext.Empty, CancellationToken.None);

        Assert.DoesNotContain(actions, action => action.Id == NodeActionIds.Reveal && action.Nodes.Contains(nodes.Store.RootNode));
    }

    private static string NativePath(string relativePath) => VFSPaths.ToNativePath(FolderPath(relativePath))!;
}
