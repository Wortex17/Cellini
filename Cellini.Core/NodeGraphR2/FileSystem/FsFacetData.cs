using Cellini.Core.VFS;

namespace Cellini.Core.NodeGraphR2.FileSystem;

/// <summary>
/// The data of an <c>fs</c> fnode: the file, directory or drive behind a canonical cnode, as the VFS listed it.
/// </summary>
/// <remarks>
/// A snapshot. A changed file is reported as dirtied, and rematerializing replaces the data.
/// </remarks>
public sealed class FsFacetData(VFSEntry entry) : FacetNodeData(entry.Name)
{
    public const string Facet = "fs";

    /// <returns>The entry as the VFS listed it, with kind, size, write time, attributes and drive details.</returns>
    public VFSEntry Entry { get; } = entry;

    /// <returns>Whether it may contain further entries, ie. it is a directory or a drive.</returns>
    public bool IsContainer => Entry.IsContainer;

    /// <returns>Whether it is hidden. Dot files count as hidden on Unix.</returns>
    public bool IsHidden => Entry.Attributes.HasFlag(FileAttributes.Hidden);
}
