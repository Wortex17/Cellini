using System.Diagnostics;
using Cellini.Core.Development;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.Store;

public sealed class MinimumDiscoveryTimeProviderTests
{
    [Theory]
    [InlineData("1500ms", 1500, 1500)]
    [InlineData("2s", 2000, 2000)]
    [InlineData("0.5s", 500, 500)]
    [InlineData("250", 250, 250)]
    [InlineData("500ms-3s", 500, 3000)]
    public void TryParse_ReadsDurationsAndRanges(string text, double shortestMilliseconds, double longestMilliseconds)
    {
        Assert.True(MinimumDiscoveryTime.TryParse(text, out var time, out var error), error);
        Assert.Equal(TimeSpan.FromMilliseconds(shortestMilliseconds), time.Shortest);
        Assert.Equal(TimeSpan.FromMilliseconds(longestMilliseconds), time.Longest);
    }

    [Theory]
    [InlineData("")]
    [InlineData("fast")]
    [InlineData("-1s")]
    [InlineData("3s-1s")]
    [InlineData("1s-2s-3s")]
    public void TryParse_RejectsInvalidText(string text)
    {
        Assert.False(MinimumDiscoveryTime.TryParse(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void DevelopmentOptions_ReadsMinimumDiscoveryTimeAndSkipsOtherArguments()
    {
        var options = DevelopmentOptions.Parse(["--session", ":temp", "--dev-min-discovery-time", "1s"], out var errors);

        Assert.Empty(errors);
        Assert.Equal(new MinimumDiscoveryTime(TimeSpan.FromSeconds(1)), options.MinimumDiscoveryTime);
    }

    [Fact]
    public void DevelopmentOptions_ReportsMissingValue()
    {
        var options = DevelopmentOptions.Parse(["--dev-min-discovery-time"], out var errors);

        Assert.Single(errors);
        Assert.Null(options.MinimumDiscoveryTime);
    }

    [Fact]
    public async Task DiscoverChildren_TakesAtLeastTheMinimumTime()
    {
        var provider = new MinimumDiscoveryTimeProvider(new InMemoryNodeProvider("a/", "b.txt"), new MinimumDiscoveryTime(TimeSpan.FromMilliseconds(300)), NullLogger<MinimumDiscoveryTimeProvider>.Instance);
        var store = new NodeStore(provider, NullLogger<NodeStore>.Instance);

        var stopwatch = Stopwatch.StartNew();
        var children = await provider.DiscoverChildrenAsync(store.RootNode, CancellationToken.None);

        Assert.Equal(2, children.Count);
        // Timers may fire a bit early on Windows
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(280), $"Took {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task ResolveAsync_SlowsDownEveryStep()
    {
        var provider = new MinimumDiscoveryTimeProvider(new InMemoryNodeProvider("a/", "a/b/"), new MinimumDiscoveryTime(TimeSpan.FromMilliseconds(150)), NullLogger<MinimumDiscoveryTimeProvider>.Instance);
        var store = new NodeStore(provider, NullLogger<NodeStore>.Instance);

        var stopwatch = Stopwatch.StartNew();
        var result = await store.ResolveAsync(NodePath.Parse("mem:///a/b"));

        Assert.NotNull(result.Node);
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(280), $"Took {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task DiscoverChildren_StopsWaitingWhenCancelled()
    {
        var provider = new MinimumDiscoveryTimeProvider(new InMemoryNodeProvider("a/"), new MinimumDiscoveryTime(TimeSpan.FromSeconds(30)), NullLogger<MinimumDiscoveryTimeProvider>.Instance);
        var store = new NodeStore(provider, NullLogger<NodeStore>.Instance);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await provider.DiscoverChildrenAsync(store.RootNode, cancellation.Token));
    }
}
