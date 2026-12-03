using System.Diagnostics;
using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.Assets;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.Hosting;
using Cellini.Core.Imaging;
using Cellini.Core.VFS;
using Cellini.Lapidary.Archive;
using Cellini.Testkit.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cellini.RT.Tests;

public sealed class CelliniRTTests
{
    [Fact]
    public async Task CommonBuilder_AddsTheCelliniModules()
    {
        using var host = TestHosts.CreateBuilder(new MockFileSystem()).Build();
        await host.StartAsync();

        Assert.IsType<ArchiveLapidary>(Assert.Single(host.Services.GetRequiredService<IRuntimeModules>().Modules));
        Assert.Equal([ArchiveEntryData.Facet], host.Services.GetRequiredService<INodeGraph>().PrivateTreeFacets);
        await host.StopAsync();
    }

    [Fact]
    public async Task FacetIcons_AreDefinedWhileTheRuntimeRuns()
    {
        using var host = TestHosts.CreateBuilder(new MockFileSystem()).Build();
        var graph = host.Services.GetRequiredService<INodeGraph>();
        var assets = host.Services.GetRequiredService<IAssetProvider>();
        await host.StartAsync();

        var archiveIcon = await assets.FetchAsync(graph.GetFacetIcon(ArchiveEntryData.Facet)!);
        var fsIcon = await assets.FetchAsync(graph.GetFacetIcon(FsFacetData.Facet)!);
        Assert.Equal(ArchiveLapidary.Icon, archiveIcon.Data);
        Assert.IsType<SymbolicIcon>(fsIcon.Data);

        await host.StopAsync();
        Assert.False(assets.Contains(graph.GetFacetIcon(ArchiveEntryData.Facet)!));
        Assert.False(assets.Contains(graph.GetFacetIcon(FsFacetData.Facet)!));
    }

    [Fact]
    public async Task Dispose_EndsListingsBeforeTheProviderIsDisposed()
    {
        var events = new List<string>();
        var builder = TestHosts.CreateBuilder(new MockFileSystem());
        // Created by the container, so the container owns and disposes it
        builder.Services.AddSingleton<ICanonicalNodeProvider>(_ => new RecordingCanonicalNodeProvider(events));
        var host = builder.Build();
        var graph = host.Services.GetRequiredService<INodeGraph>();
        graph.Pin(graph.Root.Path, expansion: new ExpansionQuery(FacetFilter.None));
        await WaitUntilAsync(() => graph.Root.ChildrenState == ChildrenListingState.Listed);

        host.Dispose();

        Assert.Equal(["start listing", "end listing", "dispose provider"], events);
    }

    [Fact]
    public async Task DevelopmentOptions_SlowDownListings()
    {
        var builder = TestHosts.CreateBuilder(new MockFileSystem(), "--dev-min-discovery-time", "300ms");
        builder.Services.AddSingleton<ICanonicalNodeProvider>(_ => new RecordingCanonicalNodeProvider([]));
        using var host = builder.Build();
        var graph = host.Services.GetRequiredService<INodeGraph>();
        var stopwatch = Stopwatch.StartNew();

        using var _ = graph.Pin(graph.Root.Path, expansion: new ExpansionQuery(FacetFilter.None));
        await WaitUntilAsync(() => graph.Root.ChildrenState == ChildrenListingState.Listed);

        Assert.True(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(290), $"Listed in {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task Defaults_MaterializeTheRealFileSystem()
    {
        var folder = Directory.CreateTempSubdirectory("cellini-tests-");
        try
        {
            var nativePath = Path.Combine(folder.FullName, "b.txt");
            File.WriteAllText(nativePath, "12345");
            using var host = TestHosts.CreateBuilder().Build();
            var graph = host.Services.GetRequiredService<INodeGraph>();

            Assert.True(VFSPath.TryFromNativePath(nativePath, out var vfsPath));
            var path = await host.Services.GetRequiredService<INodePathCasingResolver>().ResolveCasingAsync(VFSNodePaths.ToNodePath(vfsPath));
            var (pin, result) = await graph.PinAndMaterializeAsync(path, FacetFilter.Of(FsFacetData.Facet));
            using var _ = pin;

            Assert.True(result.IsSuccess, result.IsSuccess ? null : $"{result.Error.Kind} {result.Error.Message}");
            Assert.Equal(5, ((FsFacetData)((ICNode)result.Node).GetFNode(FsFacetData.Facet)!.Data).Size);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (condition())
                return;
            await Task.Delay(10);
        }
        Assert.Fail("The condition was not met in time.");
    }

    /// <summary>
    /// Cnode provider with the folder <c>a</c> at the root, recording listings, their end and disposal
    /// </summary>
    private sealed class RecordingCanonicalNodeProvider(List<string> events) : ICanonicalNodeProvider, IDisposable
    {
        public IReadOnlyCollection<string> ImmediateFacets => [];

        public string RootDisplayName => "Root";

        public ValueTask<CNodeList> ListAsync(NodePath cnodePath, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken)
        {
            events.Add("start listing");
            return ValueTask.FromResult(CNodeList.Create(cnodePath.IsRoot ? [new CNodeListEntry("a")] : [], new Listing(events)));
        }

        public void Dispose() => events.Add("dispose provider");

        private sealed class Listing(List<string> events) : IDisposable
        {
            public void Dispose() => events.Add("end listing");
        }
    }
}
