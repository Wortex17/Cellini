using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.Browsing;
using Cellini.Core.Desktop;
using Cellini.Core.Imaging;
using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Cellini.Core.Tests.VFS;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;
using static Cellini.Core.Tests.VFS.VirtualFileSystemTests;

namespace Cellini.Core.Tests.Actions;

/// <summary>
/// A VFS store over an in-memory file system, with folders (paths ending with '/') and files, eg. <c>a/</c>, <c>a/b.txt</c>
/// </summary>
internal sealed class NodeActionTestNodes : IDisposable
{
    public NodeStore Store { get; }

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
        Store = new NodeStore(new VFSNodeProvider(_vfs, NullLogger<VFSNodeProvider>.Instance), NullLogger<NodeStore>.Instance);
    }

    public async Task<Node> GetAsync(string relativePath)
    {
        var result = await Store.ResolveAsync(FolderPath(relativePath));
        Assert.True(result.IsSuccess, $"{relativePath} does not resolve");
        return result.Node;
    }

    public async Task<FacetBrowser> CreateBrowserAtAsync(string relativePath)
    {
        var browser = new FacetBrowser(Store, NullLogger<FacetBrowser>.Instance);
        await browser.NavigateAsync(FolderPath(relativePath));
        return browser;
    }

    public void Dispose() => _vfs.Dispose();

    private readonly TestFileSystem _fileSystem = new();
    private readonly VirtualFileSystem _vfs;
}

/// <summary>
/// Opens new browsers in a list, for checking which were asked for
/// </summary>
internal sealed class RecordingFacetBrowserHost : IFacetBrowserHost
{
    public List<NodePath> OpenedLocations { get; } = [];

    public void OpenFacetBrowser(NodePath location) => OpenedLocations.Add(location);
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
