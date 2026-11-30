using Cellini.Core.Browsing;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Cellini.Core.Tests.Store;
using Microsoft.Extensions.Logging.Abstractions;
using static Cellini.Core.Tests.Store.NodeStoreTests;

namespace Cellini.Core.Tests.Browsing;

public class FacetBrowserTests
{
    [Fact(Skip = "Flaky when the whole suite runs in parallel, also without the new graph code. Covers the old model, which refactoring step 5 removes. See design/Refactoring.md.")]
    public async Task RenamedAncestor_MovesLocationAndHistory()
    {
        var store = new NodeStore(new InMemoryNodeProvider("a/", "a/b/", "a/b/c/", "a/d/"), NullLogger<NodeStore>.Instance);
        using var browser = new FacetBrowser(store, NullLogger<FacetBrowser>.Instance);
        await browser.NavigateAsync(NodePath.Parse("mem:///a/b"));
        await browser.NavigateAsync(NodePath.Parse("mem:///a/d"));
        await browser.NavigateAsync(NodePath.Parse("mem:///a/b/c"));
        var location = browser.LocationNode!;

        store.RenameChild(store.TryGetNode(NodePath.Parse("mem:///a"))!, "b", "x");
        await WaitUntil(() => browser.LocationPath == NodePath.Parse("mem:///a/x/c"));
        var locationAfterRename = browser.LocationNode;
        await browser.GoBackAsync();
        var firstBack = browser.LocationPath;
        await browser.GoBackAsync();

        Assert.Same(location, locationAfterRename);
        Assert.Equal(NodePath.Parse("mem:///a/d"), firstBack);
        Assert.Equal(NodePath.Parse("mem:///a/x"), browser.LocationPath);
    }
    [Fact]
    public async Task GoBackSteps_MovesSkippedEntriesToForward()
    {
        using var browser = await CreateBrowserAtAsync("a", "a/b", "a/b/c", "a/d");

        await browser.GoBackAsync(2);

        AssertHistory([Path("a")], Path("a/b"), [Path("a/b/c"), Path("a/d")], browser.CaptureHistory()!);
    }

    [Fact]
    public async Task GoForwardSteps_GoesAsFarAsTheHistoryReaches()
    {
        using var browser = await CreateBrowserAtAsync("a", "a/b", "a/b/c", "a/d");
        await browser.GoBackAsync(3);

        await browser.GoForwardAsync(5);

        AssertHistory([Path("a/b/c"), Path("a/b"), Path("a")], Path("a/d"), [], browser.CaptureHistory()!);
    }

    [Fact]
    public async Task RestoreHistory_ReplacesHistoryAndShowsCurrent()
    {
        using var browser = await CreateBrowserAtAsync("a", "a/d");
        var history = new NavigationHistory([Path("a/b"), Path("a")], Path("a/b/c"), [Path("a/d")]);

        await browser.RestoreHistoryAsync(history);
        await browser.GoBackAsync();

        Assert.Equal(Path("a/b"), browser.LocationPath);
        AssertHistory([Path("a")], Path("a/b"), [Path("a/b/c"), Path("a/d")], browser.CaptureHistory()!);
    }

    [Fact]
    public void NavigationHistoryMove_MatchesTheBrowser()
    {
        var history = new NavigationHistory([Path("a/b"), Path("a")], Path("a/b/c"), [Path("a/d")]);

        AssertHistory([], Path("a"), [Path("a/b"), Path("a/b/c"), Path("a/d")], history.MoveBack(2));
        AssertHistory([Path("a/b/c"), Path("a/b"), Path("a")], Path("a/d"), [], history.MoveForward(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => history.MoveBack(3));
    }

    private static async Task<FacetBrowser> CreateBrowserAtAsync(params string[] paths)
    {
        var store = new NodeStore(new InMemoryNodeProvider("a/", "a/b/", "a/b/c/", "a/d/"), NullLogger<NodeStore>.Instance);
        var browser = new FacetBrowser(store, NullLogger<FacetBrowser>.Instance);
        foreach (var path in paths)
            await browser.NavigateAsync(Path(path));
        return browser;
    }

    private static NodePath Path(string path) => NodePath.Parse($"mem:///{path}");

    private static void AssertHistory(NodePath[] back, NodePath current, NodePath[] forward, NavigationHistory actual)
    {
        Assert.Equal(back, actual.Back);
        Assert.Equal(current, actual.Current);
        Assert.Equal(forward, actual.Forward);
    }
}
