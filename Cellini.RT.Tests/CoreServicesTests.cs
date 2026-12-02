using System.Diagnostics;
using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.Desktop;
using Cellini.Core.Development;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.RT.Tests;

public class CoreServicesTests
{
    [Fact]
    public async Task Dispose_EndsListingsBeforeShellAndProviderAreDisposed()
    {
        var events = new List<string>();
        var services = new CoreServices(new CoreServicesOptions
        {
            FileSystem = new MockFileSystem(),
            CreateCanonicalNodeProvider = (_, _) => new RecordingCanonicalNodeProvider(events),
            CreateDesktopShell = _ => new RecordingDesktopShell(events),
        }, NullLoggerFactory.Instance);
        var root = services.NodeGraph.Root;
        services.NodeGraph.Pin(root.Path, expansion: new ExpansionQuery(FacetFilter.None));
        await WaitUntilAsync(() => root.ChildrenState == ChildrenListingState.Listed);

        services.Dispose();

        Assert.Equal(["start listing", "dispose shell", "end listing", "dispose provider"], events);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => services.VirtualFileSystem.ListAsync(VFSPath.Root));
    }

    [Fact]
    public async Task Constructor_WrapsCanonicalProviderAsDevelopmentOptionsAsk()
    {
        using var services = new CoreServices(new CoreServicesOptions
        {
            FileSystem = new MockFileSystem(),
            CreateCanonicalNodeProvider = (_, _) => new RecordingCanonicalNodeProvider([]),
            Development = new DevelopmentOptions(new MinimumDiscoveryTime(TimeSpan.FromMilliseconds(300))),
            CreateDesktopShell = _ => null,
        }, NullLoggerFactory.Instance);
        var root = services.NodeGraph.Root;
        var stopwatch = Stopwatch.StartNew();

        using var _ = services.NodeGraph.Pin(root.Path, expansion: new ExpansionQuery(FacetFilter.None));
        await WaitUntilAsync(() => root.ChildrenState == ChildrenListingState.Listed);

        Assert.True(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(290), $"Listed in {stopwatch.Elapsed}");
        Assert.Null(services.DesktopShell);
    }

    [Fact]
    public void Defaults_ComposeFsAndArchive()
    {
        using var services = new CoreServices(new CoreServicesOptions { FileSystem = new MockFileSystem(), CreateDesktopShell = _ => null }, NullLoggerFactory.Instance);

        Assert.Equal(["archive"], services.NodeGraph.PrivateTreeFacets);
    }

    [Fact]
    public void Constructor_DisposesWhatItCreatedWhenFailing()
    {
        var events = new List<string>();

        Assert.Throws<InvalidOperationException>(() => new CoreServices(new CoreServicesOptions
        {
            FileSystem = new MockFileSystem(),
            CreateCanonicalNodeProvider = (_, _) => new RecordingCanonicalNodeProvider(events),
            CreateDesktopShell = _ => throw new InvalidOperationException("No shell"),
        }, NullLoggerFactory.Instance));

        Assert.Equal(["dispose provider"], events);
    }

    [Fact]
    public async Task Defaults_MaterializeTheRealFileSystem()
    {
        var folder = Directory.CreateTempSubdirectory("cellini-tests-");
        try
        {
            var nativePath = Path.Combine(folder.FullName, "b.txt");
            File.WriteAllText(nativePath, "12345");
            using var services = new CoreServices(new CoreServicesOptions { CreateDesktopShell = _ => null }, NullLoggerFactory.Instance);

            Assert.True(VFSPath.TryFromNativePath(nativePath, out var vfsPath));
            var path = await services.PathCasingResolver.ResolveCasingAsync(VFSNodePaths.ToNodePath(vfsPath));
            var (pin, result) = await services.NodeGraph.PinAndMaterializeAsync(path, FacetFilter.Of(FsFacetData.Facet));
            using var _ = pin;

            Assert.True(result.IsSuccess, result.IsSuccess ? null : $"{result.Error.Kind} {result.Error.Message}");
            Assert.Equal(5, ((FsFacetData)((ICNode)result.Node).GetFNode(FsFacetData.Facet)!.Data).Entry.Size);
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

    private sealed class RecordingDesktopShell(List<string> events) : IDesktopShell, IDisposable
    {
        public string RevealLabel => "Reveal";

        public ValueTask<DesktopApplication?> GetDefaultApplicationAsync(string nativePath, CancellationToken cancellationToken = default) => ValueTask.FromResult<DesktopApplication?>(null);

        public Task OpenWithDefaultApplicationsAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RevealAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void Dispose() => events.Add("dispose shell");
    }
}
