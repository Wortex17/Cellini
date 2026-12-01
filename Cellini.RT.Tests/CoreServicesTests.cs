using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.Desktop;
using Cellini.Core.Development;
using Cellini.Core.NodeGraphR2.FileSystem;
using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.RT.Tests;

public class CoreServicesTests
{
    [Fact]
    public async Task Dispose_StopsObservingBeforeShellAndProviderAreDisposed()
    {
        var events = new List<string>();
        var services = new CoreServices(new CoreServicesOptions
        {
            FileSystem = new MockFileSystem(),
            CreateRootProvider = (_, _) => new RecordingRootProvider(events),
            CreateDesktopShell = _ => new RecordingDesktopShell(events),
        }, NullLoggerFactory.Instance);
        var folder = (await services.Store.ResolveAsync(NodePath.Parse("rec:///a"))).Node!;
        services.Store.AcquireViewState(this, folder, NodeViewState.Visited);

        services.Dispose();

        Assert.Equal(["start observing a", "dispose shell", "stop observing a", "dispose provider"], events);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => services.VirtualFileSystem.ListAsync(VFSPaths.RootPath));
    }

    [Fact]
    public void Constructor_WrapsRootProviderAsDevelopmentOptionsAsk()
    {
        INodeRootProvider? createdProvider = null;
        using var services = new CoreServices(new CoreServicesOptions
        {
            FileSystem = new MockFileSystem(),
            CreateRootProvider = (_, _) => createdProvider = new RecordingRootProvider([]),
            Development = new DevelopmentOptions(new MinimumDiscoveryTime(TimeSpan.FromMilliseconds(1))),
            CreateDesktopShell = _ => null,
        }, NullLoggerFactory.Instance);

        var wrapper = Assert.IsType<MinimumDiscoveryTimeProvider>(services.RootProvider);
        Assert.Same(createdProvider, wrapper.InnerProvider);
        Assert.Null(services.DesktopShell);
    }

    [Fact]
    public void Constructor_DisposesWhatItCreatedWhenFailing()
    {
        var events = new List<string>();

        Assert.Throws<InvalidOperationException>(() => new CoreServices(new CoreServicesOptions
        {
            FileSystem = new MockFileSystem(),
            CreateRootProvider = (_, _) => new RecordingRootProvider(events),
            CreateDesktopShell = _ => throw new InvalidOperationException("No shell"),
        }, NullLoggerFactory.Instance));

        Assert.Equal(["dispose provider"], events);
    }

    [Fact]
    public async Task Defaults_BrowseTheRealFileSystem()
    {
        var folder = Directory.CreateTempSubdirectory("cellini-tests-");
        try
        {
            var nativePath = Path.Combine(folder.FullName, "b.txt");
            File.WriteAllText(nativePath, "12345");
            using var services = new CoreServices(new CoreServicesOptions { CreateDesktopShell = _ => null }, NullLoggerFactory.Instance);

            Assert.True(VFSPaths.TryFromNativePath(nativePath, out var path));
            var result = await services.Store.ResolveAsync(path);

            Assert.IsType<VFSNodeProvider>(services.RootProvider);
            Assert.True(result.IsSuccess, result.IsSuccess ? null : $"{result.Error.Kind} {result.Error.Message}");
            Assert.Equal(5, result.Node.Attributes.Size);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Defaults_NodeGraphMaterializesTheRealFileSystem()
    {
        var folder = Directory.CreateTempSubdirectory("cellini-tests-");
        try
        {
            var nativePath = Path.Combine(folder.FullName, "b.txt");
            File.WriteAllText(nativePath, "12345");
            using var services = new CoreServices(new CoreServicesOptions { CreateDesktopShell = _ => null }, NullLoggerFactory.Instance);

            Assert.True(VFSPath.TryFromNativePath(nativePath, out var vfsPath));
            var path = await services.PathCasingResolver.ResolveCasingAsync(VFSNodePaths.ToNodePath(vfsPath));
            // The old model still owns the plain names, eg. NodePath, until it is removed
            var (pin, result) = await services.NodeGraph.PinAndMaterializeAsync(path, Cellini.Core.NodeGraphR2.FacetFilter.Of(FsFacetData.Facet));
            using var _ = pin;

            Assert.True(result.IsSuccess, result.IsSuccess ? null : $"{result.Error.Kind} {result.Error.Message}");
            Assert.Equal(5, ((FsFacetData)((Cellini.Core.NodeGraphR2.ICNode)result.Node).GetFNode(FsFacetData.Facet)!.Data).Entry.Size);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Root provider with the folder <c>a</c>, recording observation and disposal
    /// </summary>
    private sealed class RecordingRootProvider(List<string> events) : INodeRootProvider, IDisposable
    {
        public string Name => "Recording";

        public string Scheme => "rec";

        public NodeAttributes DescribeRoot() => new("Root", IsContainer: true);

        public ValueTask<NodeDescriptor?> DiscoverChildAsync(Node parent, string segment, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult<NodeDescriptor?>(segment == "a" ? new NodeDescriptor("a", new NodeAttributes("a", IsContainer: true)) : null);
        }

        public ValueTask<IReadOnlyList<NodeDescriptor>> DiscoverChildrenAsync(Node parent, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult<IReadOnlyList<NodeDescriptor>>([]);
        }

        public void StartObservingNode(Node node, INodeStore store) => events.Add($"start observing {node.Attributes.DisplayName}");

        public void StopObservingNode(Node node) => events.Add($"stop observing {node.Attributes.DisplayName}");

        public void Dispose() => events.Add("dispose provider");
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
