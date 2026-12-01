using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.Desktop;
using Cellini.Core.Imaging;
using Cellini.Core.NodeGraphR2;
using Cellini.Core.NodeGraphR2.FileSystem;
using Cellini.Core.Tests.VFS;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.Actions;

/// <summary>
/// A node graph with the VFS providers over an in-memory file system, with folders (paths ending with '/') and files, eg. <c>a/</c>, <c>a/b.txt</c>
/// </summary>
internal sealed class NodeActionTestNodes : IDisposable
{
    public NodeGraph Graph { get; }

    public NodeActionTestNodes(params string[] entries)
    {
        foreach (var entry in entries)
        {
            if (entry.EndsWith('/'))
                _fileSystem.Mock.AddDirectory(TestFileSystem.NativePath(entry.TrimEnd('/')));
            else
                _fileSystem.Mock.AddFile(TestFileSystem.NativePath(entry), new MockFileData(""));
        }
        _vfs = new VirtualFileSystem(_fileSystem, NullLogger<VirtualFileSystem>.Instance);
        Graph = new NodeGraph(
            new VFSCanonicalNodeProvider(_vfs, NullLogger<VFSCanonicalNodeProvider>.Instance),
            new FacetProviderLocator([new FsFacetProvider(NullLogger<FsFacetProvider>.Instance)]),
            _vfs,
            NullLogger<NodeGraph>.Instance);
    }

    /// <returns>The cnode at <paramref name="relativePath"/> with its <c>fs</c> fnode, pinned until disposal</returns>
    public async Task<ICNode> GetAsync(string relativePath)
    {
        var (pin, result) = await Graph.PinAndMaterializeAsync(PathOf(relativePath), FacetFilter.Of(FsFacetData.Facet));
        _pins.Add(pin);
        Assert.True(result.IsSuccess, $"{relativePath} cannot be materialized");
        return (ICNode)result.Node;
    }

    public async Task<FacetBrowser> CreateBrowserAtAsync(string relativePath)
    {
        var browser = new FacetBrowser(Graph, NullLogger<FacetBrowser>.Instance);
        await browser.NavigateAsync(PathOf(relativePath));
        return browser;
    }

    public static NodePath PathOf(string relativePath)
    {
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath(relativePath), out var vfsPath));
        return VFSNodePaths.ToNodePath(vfsPath);
    }

    public void Dispose()
    {
        foreach (var pin in _pins)
            pin.Dispose();
        Graph.Dispose();
        _vfs.Dispose();
    }

    private readonly TestFileSystem _fileSystem = new();
    private readonly VirtualFileSystem _vfs;
    private readonly List<PinHandle> _pins = [];
}

/// <summary>
/// Opens new browsers in a list, for checking which were asked for
/// </summary>
internal sealed class RecordingBrowserHost : INodeGraphBrowserHost
{
    public List<NodePath> OpenedLocations { get; } = [];

    public void OpenBrowser(NodePath location) => OpenedLocations.Add(location);
}

/// <summary>
/// Records what it is asked to open and reveal; <c>.txt</c> files open with "Test Editor", <c>.png</c> with "Test Viewer"
/// </summary>
internal sealed class RecordingDesktopShell : IDesktopShell
{
    public List<IReadOnlyList<string>> OpenedPaths { get; } = [];

    public List<IReadOnlyList<string>> RevealedPaths { get; } = [];

    public string RevealLabel => "Reveal in test shell";

    public ValueTask<DesktopApplication?> GetDefaultApplicationAsync(string nativePath, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(Path.GetExtension(nativePath) switch
        {
            ".txt" => new DesktopApplication("Test Editor", EditorIcon),
            ".png" => new DesktopApplication("Test Viewer", null),
            _ => null,
        });

    public static EncodedImage EditorIcon { get; } = PngEncoder.EncodeBgra(1, 1, [0, 0, 0, 255]);

    public Task OpenWithDefaultApplicationsAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default)
    {
        OpenedPaths.Add(nativePaths);
        return Task.CompletedTask;
    }

    public Task RevealAsync(IReadOnlyList<string> nativePaths, CancellationToken cancellationToken = default)
    {
        RevealedPaths.Add(nativePaths);
        return Task.CompletedTask;
    }
}
