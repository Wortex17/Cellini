using Cellini.Core.Nodes;
using Cellini.Core.Store;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.VFS;

/// <summary>
/// Root provider of the core graph: a structural wrapper over the local file system.
/// The root lists the drives on Windows and is <c>/</c> on Linux. Watches observed folders for changes.
/// </summary>
/// <remarks>
/// Talks to <see cref="System.IO"/> directly for now.
/// TODO Split into IO abstraction, VFS (listing cache, shared watchers) and this structural provider, see docs/FacetBrowserDesign.md
/// </remarks>
public sealed class VFSNodeProvider : INodeRootProvider
{
    public VFSNodeProvider(ILogger<VFSNodeProvider> logger)
    {
        _logger = logger;
    }

    public string Name => "VFS";

    public string Scheme => VFSPaths.Scheme;

    public NodeAttributes DescribeRoot()
    {
        return OperatingSystem.IsWindows()
            ? new NodeAttributes("This PC", IsContainer: true)
            : new NodeAttributes("/", IsContainer: true) { TypeDescription = FolderTypeDescription };
    }

    public ValueTask<NodeDescriptor?> DiscoverChildAsync(Node parent, string segment, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows() && parent.Path.IsRoot)
        {
            var driveRoot = Directory.GetLogicalDrives()
                .FirstOrDefault(root => string.Equals(GetDriveSegment(root), segment, StringComparison.OrdinalIgnoreCase));
            return ValueTask.FromResult(driveRoot is null ? null : DescribeDrive(driveRoot));
        }

        var parentNativePath = RequireNativePath(parent);
        var info = FindChildInfo(parentNativePath, segment);
        return ValueTask.FromResult(info is null ? null : Describe(info));
    }

    public ValueTask<IReadOnlyList<NodeDescriptor>> DiscoverChildrenAsync(Node parent, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows() && parent.Path.IsRoot)
            return ValueTask.FromResult<IReadOnlyList<NodeDescriptor>>([.. Directory.GetLogicalDrives().Select(DescribeDrive)]);

        var directory = new DirectoryInfo(RequireNativePath(parent));
        var descriptors = new List<NodeDescriptor>();
        foreach (var info in directory.EnumerateFileSystemInfos("*", _enumerationOptions))
        {
            cancellationToken.ThrowIfCancellationRequested();
            descriptors.Add(Describe(info));
        }
        return ValueTask.FromResult<IReadOnlyList<NodeDescriptor>>(descriptors);
    }

    public void StartObservingNode(Node node, INodeStore store)
    {
        // TODO Watch drive arrival and removal for the Windows root
        if (VFSPaths.ToNativePath(node.Path) is not { } nativePath)
            return;

        FileSystemWatcher watcher;
        try
        {
            // Note that Linux inotify watches are limited (fs.inotify.max_user_watches), another reason to only watch observed folders
            watcher = new FileSystemWatcher(nativePath)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes,
            };
            // Any change rediscovers the whole folder; the store debounces bursts and keeps unchanged node instances
            FileSystemEventHandler handleChange = (_, _) => store.InvalidateChildren(node);
            watcher.Created += handleChange;
            watcher.Deleted += handleChange;
            watcher.Changed += handleChange;
            watcher.Renamed += (_, _) => store.InvalidateChildren(node);
            // Buffer overflow or the folder vanished: we no longer know what changed
            watcher.Error += (_, e) =>
            {
                _logger.LogDebug("Watching {NodePath} failed, rediscovering it: {ErrorMessage}", node.Path, e.GetException().Message);
                store.InvalidateChildren(node);
            };
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // Not watchable (vanished, inaccessible, unsupported network share); the folder still refreshes on every visit
            _logger.LogDebug("Cannot watch {NodePath} for changes, it refreshes on every visit only: {ErrorMessage}", node.Path, exception.Message);
            return;
        }

        lock (_lock)
        {
            if (_watchersByNode.Remove(node, out var previousWatcher))
                previousWatcher.Dispose();
            _watchersByNode.Add(node, watcher);
        }
    }

    public void StopObservingNode(Node node)
    {
        lock (_lock)
        {
            if (_watchersByNode.Remove(node, out var watcher))
                watcher.Dispose();
        }
    }

    private static string RequireNativePath(Node node)
    {
        return VFSPaths.ToNativePath(node.Path)
            ?? throw new ArgumentException($"'{node.Path}' has no native file system path.", nameof(node));
    }

    private static FileSystemInfo? FindChildInfo(string parentNativePath, string segment)
    {
        if (OperatingSystem.IsWindows())
        {
            // Names cannot contain wildcards on Windows, so a wildcard in the segment cannot denote a child
            if (segment.IndexOfAny(['*', '?']) >= 0)
                return null;
            // Enumerate with the name as pattern to get the actual casing; plain FileInfo would keep the typed casing
            return new DirectoryInfo(parentNativePath).EnumerateFileSystemInfos(segment, _enumerationOptions).FirstOrDefault();
        }

        var childPath = Path.Join(parentNativePath, segment);
        if (Directory.Exists(childPath))
            return new DirectoryInfo(childPath);
        return File.Exists(childPath) ? new FileInfo(childPath) : null;
    }

    private static NodeDescriptor Describe(FileSystemInfo info)
    {
        var isDirectory = info is DirectoryInfo;
        var attributes = new NodeAttributes(info.Name, isDirectory)
        {
            Size = info is FileInfo fileInfo ? fileInfo.Length : null,
            ModifiedTime = info.LastWriteTime,
            TypeDescription = isDirectory ? FolderTypeDescription : DescribeFileType(info.Extension),
            // .NET reports dot files as hidden on Unix
            IsHidden = info.Attributes.HasFlag(FileAttributes.Hidden),
            IsLink = info.Attributes.HasFlag(FileAttributes.ReparsePoint),
        };
        return new NodeDescriptor(info.Name, attributes);
    }

    private static NodeDescriptor DescribeDrive(string driveRoot)
    {
        var segment = GetDriveSegment(driveRoot);
        var displayName = segment;
        string? typeDescription = null;
        try
        {
            var drive = new DriveInfo(driveRoot);
            typeDescription = drive.DriveType switch
            {
                DriveType.Fixed => "Local Disk",
                DriveType.Removable => "Removable Disk",
                DriveType.Network => "Network Drive",
                DriveType.CDRom => "CD Drive",
                DriveType.Ram => "RAM Disk",
                _ => "Drive",
            };
            // Reading the label of a drive without medium fails, so only ask ready drives
            var label = drive.IsReady ? drive.VolumeLabel : "";
            displayName = $"{(string.IsNullOrEmpty(label) ? typeDescription : label)} ({segment})";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Keep the plain drive letter
        }
        return new NodeDescriptor(segment, new NodeAttributes(displayName, IsContainer: true) { TypeDescription = typeDescription });
    }

    private static string GetDriveSegment(string driveRoot) => driveRoot.TrimEnd('\\', '/').ToUpperInvariant();

    private static string DescribeFileType(string extension)
    {
        return extension.Length > 1 ? $"{extension[1..].ToUpperInvariant()} File" : "File";
    }

    private const string FolderTypeDescription = "File folder";

    private readonly ILogger<VFSNodeProvider> _logger;
    private readonly Lock _lock = new();
    private readonly Dictionary<Node, FileSystemWatcher> _watchersByNode = [];

    // Do not ignore inaccessible entries: that would also silently turn an inaccessible folder into an empty listing
    private static readonly EnumerationOptions _enumerationOptions = new() { IgnoreInaccessible = false, AttributesToSkip = 0, RecurseSubdirectories = false };
}
