using Cellini.Core.VFS;

namespace Cellini.Core.NodeGraphR2.FileSystem;

/// <summary>
/// The data of an <c>fs</c> fnode: the file, directory or drive behind a canonical cnode, as the VFS listed it.
/// </summary>
/// <remarks>
/// A snapshot. A changed file is reported as dirtied, and rematerializing replaces the data.
/// The display name is the entry name, except for drives, eg. <c>Data (D:)</c> with their volume label or <c>Local Disk (C:)</c> without.
/// </remarks>
public sealed class FsFacetData(VFSEntry entry) : FacetNodeData(DescribeDisplayName(entry))
{
    public const string Facet = "fs";

    /// <returns>The entry as the VFS listed it, with kind, size, write time, attributes and drive details.</returns>
    public VFSEntry Entry { get; } = entry;

    /// <returns>Whether it may contain further entries, ie. it is a directory or a drive.</returns>
    public bool IsContainer => Entry.IsContainer;

    /// <returns>Whether it is hidden. Dot files count as hidden on Unix.</returns>
    public bool IsHidden => Entry.Attributes.HasFlag(FileAttributes.Hidden);

    /// <returns>Whether it is a link to another location, eg. a symbolic link or junction.</returns>
    public bool IsLink => Entry.Attributes.HasFlag(FileAttributes.ReparsePoint);

    /// <returns>A short, human readable kind, eg. <c>File folder</c>, <c>TXT File</c> or <c>Local Disk</c>. <c>null</c> for a drive of unknown type.</returns>
    public string? TypeDescription { get; } = DescribeType(entry);

    private static string DescribeDisplayName(VFSEntry entry)
    {
        // Keep the plain drive letter if nothing else is known
        if (entry.Kind != VFSEntryKind.Drive || DescribeType(entry) is not { } typeDescription)
            return entry.Name;
        return $"{(string.IsNullOrEmpty(entry.VolumeLabel) ? typeDescription : entry.VolumeLabel)} ({entry.Name})";
    }

    private static string? DescribeType(VFSEntry entry)
    {
        return entry.Kind switch
        {
            VFSEntryKind.Directory => "File folder",
            VFSEntryKind.Drive => entry.DriveType switch
            {
                null => null,
                DriveType.Fixed => "Local Disk",
                DriveType.Removable => "Removable Disk",
                DriveType.Network => "Network Drive",
                DriveType.CDRom => "CD Drive",
                DriveType.Ram => "RAM Disk",
                _ => "Drive",
            },
            _ => Path.GetExtension(entry.Name) is { Length: > 1 } extension ? $"{extension[1..].ToUpperInvariant()} File" : "File",
        };
    }
}
