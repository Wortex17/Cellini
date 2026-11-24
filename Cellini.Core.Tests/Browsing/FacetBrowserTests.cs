using Cellini.Core.Browsing;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Cellini.Core.Tests.Store;
using Microsoft.Extensions.Logging.Abstractions;
using static Cellini.Core.Tests.Store.NodeStoreTests;

namespace Cellini.Core.Tests.Browsing;

public class FacetBrowserTests
{
    [Fact]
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
}
