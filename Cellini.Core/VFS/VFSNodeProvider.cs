using Cellini.Core.Nodes;
using Cellini.Core.Store;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.VFS;

/// <summary>
/// Root provider of the core graph: structural nodes (drives, folders, files) wrapping a <see cref="IVirtualFileSystem"/>.
/// The root lists the drives on Windows and is <c>/</c> on Linux. Watches observed folders, and the drives on Windows, for changes.
/// </summary>
/// <remarks>
/// Does no IO of its own. Listings and watchers are shared with other users of the same <see cref="IVirtualFileSystem"/>.
/// Disposing ends the remaining watch subscriptions, but not the VFS, which belongs to whoever created it.
/// </remarks>
public sealed class VFSNodeProvider : INodeRootProvider, IDisposable
{
    public VFSNodeProvider(IVirtualFileSystem fileSystem, ILogger<VFSNodeProvider> logger)
    {
        _fileSystem = fileSystem;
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

    public async ValueTask<NodeDescriptor?> DiscoverChildAsync(Node parent, string segment, CancellationToken cancellationToken)
    {
        var entry = await _fileSystem.GetEntryAsync(parent.Path, segment, cancellationToken);
        return entry is null ? null : Describe(entry);
    }

    public async ValueTask<IReadOnlyList<NodeDescriptor>> DiscoverChildrenAsync(Node parent, CancellationToken cancellationToken)
    {
        var entries = await _fileSystem.ListAsync(parent.Path, cancellationToken);
        return [.. entries.Select(Describe)];
    }

    public void StartObservingNode(Node node, INodeStore store)
    {
        lock (_lock)
        {
            if (_isDisposed)
            {
                _logger.LogTrace("Not watching {NodePath}, as the provider is disposed", node.Path);
                return;
            }
        }
        var subscription = _fileSystem.Watch(node.Path, change =>
        {
            // Re-key renamed children in place, so their instances and the visitors on them survive
            if (change is { Kind: VFSChangeKind.Renamed, OldName: { } oldName, Name: { } newName })
                store.RenameChild(node, oldName, newName);
            // Any change rediscovers the whole folder, which also updates the renamed child's attributes;
            // the store debounces bursts and keeps unchanged node instances
            _logger.LogTrace("Rediscovering {NodePath} after {ChangeKind} {EntryName}", node.Path, change.Kind, change.Name);
            store.InvalidateChildren(node);
        });

        lock (_lock)
        {
            if (_isDisposed)
            {
                subscription.Dispose();
                return;
            }
            if (_subscriptionsByNode.Remove(node, out var previousSubscription))
                previousSubscription.Dispose();
            _subscriptionsByNode.Add(node, subscription);
        }
    }

    public void StopObservingNode(Node node)
    {
        lock (_lock)
        {
            if (_subscriptionsByNode.Remove(node, out var subscription))
                subscription.Dispose();
        }
    }

    public void Dispose()
    {
        List<IDisposable> subscriptions;
        lock (_lock)
        {
            if (_isDisposed)
                return;
            _isDisposed = true;
            subscriptions = [.. _subscriptionsByNode.Values];
            _subscriptionsByNode.Clear();
        }
        foreach (var subscription in subscriptions)
            subscription.Dispose();
        _logger.LogDebug("Disposed the VFS node provider, ending {SubscriptionCount} watch subscriptions", subscriptions.Count);
    }

    private static NodeDescriptor Describe(VFSEntry entry)
    {
        if (entry.Kind == VFSEntryKind.Drive)
            return DescribeDrive(entry);

        var isDirectory = entry.Kind == VFSEntryKind.Directory;
        var attributes = new NodeAttributes(entry.Name, isDirectory)
        {
            Size = entry.Size,
            ModifiedTime = entry.ModifiedTime,
            TypeDescription = isDirectory ? FolderTypeDescription : DescribeFileType(Path.GetExtension(entry.Name)),
            IsHidden = entry.Attributes.HasFlag(FileAttributes.Hidden),
            IsLink = entry.Attributes.HasFlag(FileAttributes.ReparsePoint),
        };
        return new NodeDescriptor(entry.Name, attributes);
    }

    private static NodeDescriptor DescribeDrive(VFSEntry entry)
    {
        var typeDescription = entry.DriveType switch
        {
            null => null,
            DriveType.Fixed => "Local Disk",
            DriveType.Removable => "Removable Disk",
            DriveType.Network => "Network Drive",
            DriveType.CDRom => "CD Drive",
            DriveType.Ram => "RAM Disk",
            _ => "Drive",
        };
        // Keep the plain drive letter if nothing else is known
        var displayName = typeDescription is null
            ? entry.Name
            : $"{(string.IsNullOrEmpty(entry.VolumeLabel) ? typeDescription : entry.VolumeLabel)} ({entry.Name})";
        return new NodeDescriptor(entry.Name, new NodeAttributes(displayName, IsContainer: true) { TypeDescription = typeDescription });
    }

    private static string DescribeFileType(string extension)
    {
        return extension.Length > 1 ? $"{extension[1..].ToUpperInvariant()} File" : "File";
    }

    private const string FolderTypeDescription = "File folder";

    private readonly IVirtualFileSystem _fileSystem;
    private readonly ILogger<VFSNodeProvider> _logger;
    private readonly Lock _lock = new();
    private readonly Dictionary<Node, IDisposable> _subscriptionsByNode = [];
    private bool _isDisposed;
}
