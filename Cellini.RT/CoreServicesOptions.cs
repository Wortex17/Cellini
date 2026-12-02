using System.IO.Abstractions;
using Cellini.Core.Desktop;
using Cellini.Core.Development;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.VFS;
using Cellini.Lapidary.Archive;
using Microsoft.Extensions.Logging;

namespace Cellini.RT;

/// <summary>
/// What <see cref="CoreServices"/> creates its objects from. The defaults are what the desktop app uses.
/// </summary>
/// <remarks>
/// Factories hand over ownership: <see cref="CoreServices"/> disposes what they return if it is <see cref="IDisposable"/>.
/// Note that a factory returning an object owned elsewhere gets it disposed as well, unless it is not <see cref="IDisposable"/>.
/// </remarks>
public sealed class CoreServicesOptions
{
    /// <summary>
    /// The file system the VFS reads. Defaults to the real one; tests may pass an in-memory one.
    /// </summary>
    public IFileSystem FileSystem { get; init; } = new FileSystem();

    /// <summary>
    /// Creates the cnode provider of the node graph, over the VFS. Defaults to a <see cref="VFSCanonicalNodeProvider"/>.
    /// </summary>
    /// <remarks>The VFS is created anyway, eg. for components that read file data directly, even if the cnode provider does not use it.</remarks>
    public Func<IVirtualFileSystem, ILoggerFactory, ICanonicalNodeProvider> CreateCanonicalNodeProvider { get; init; } =
        (virtualFileSystem, loggerFactory) => new VFSCanonicalNodeProvider(virtualFileSystem, loggerFactory.CreateLogger<VFSCanonicalNodeProvider>());

    /// <summary>
    /// Creates the facet providers of the node graph. Defaults to <c>fs</c> (<see cref="FsFacetProvider"/>) and <c>archive</c> (<see cref="ArchiveFacetProvider"/>).
    /// </summary>
    /// <remarks>
    /// Gets the VFS and the cnode provider created by <see cref="CreateCanonicalNodeProvider"/>, before development aids wrap it, eg. to create the matching <c>fs</c> provider.
    /// Registered by hand until modules are composed with the Generic Host, see design/Modules.md.
    /// </remarks>
    public Func<IVirtualFileSystem, ICanonicalNodeProvider, ILoggerFactory, IReadOnlyList<IFacetProvider>> CreateFacetProviders { get; init; } =
        (virtualFileSystem, _, loggerFactory) =>
        [
            new FsFacetProvider(loggerFactory.CreateLogger<FsFacetProvider>()),
            new ArchiveFacetProvider(virtualFileSystem, loggerFactory.CreateLogger<ArchiveFacetProvider>()),
        ];

    /// <summary>
    /// Development aids applied to the cnode provider, eg. slowing down listings. Defaults to none.
    /// </summary>
    public DevelopmentOptions Development { get; init; } = DevelopmentOptions.None;

    /// <summary>
    /// Creates the desktop shell that opens and reveals files. Defaults to the shell of the running platform.
    /// Return <c>null</c> to offer browsing actions only, eg. in tests and perf checks, so nothing opens files or file manager windows.
    /// </summary>
    public Func<ILoggerFactory, IDesktopShell?> CreateDesktopShell { get; init; } = DesktopShells.CreateForCurrentPlatform;
}
