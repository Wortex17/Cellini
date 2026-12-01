using System.Diagnostics.CodeAnalysis;
using Cellini.Core.VFS;

namespace Cellini.Core.NodeGraphR2.FileSystem;

/// <summary>
/// Reads the <c>fs</c> Facet of nodes, for consumers that treat cnodes as files and folders, eg. the file browser paradigm and the desktop shell.
/// </summary>
public static class FsNodes
{
    /// <returns>
    /// The <c>fs</c> data of a cnode, or of an <c>fs</c> fnode itself. <c>null</c> for other fnodes and for cnodes without <c>fs</c>, eg. the virtual root.
    /// </returns>
    public static FsFacetData? GetFsData(INode node)
    {
        return node switch
        {
            ICNode cnode => cnode.GetFNode(FsFacetData.Facet)?.Data as FsFacetData,
            IFNode { Facet: FsFacetData.Facet } fnode => fnode.Data as FsFacetData,
            _ => null,
        };
    }

    /// <returns>Whether the node is a directory or drive, or the root <c>node:///</c>, which lists the drives on Windows and is <c>/</c> elsewhere.</returns>
    public static bool IsContainer(INode node)
    {
        return GetFsData(node)?.IsContainer ?? node is ICNode { Path.IsRoot: true };
    }

    /// <returns>Whether the node is a canonical cnode or its <c>fs</c> fnode, with the VFS path of the cnode.</returns>
    public static bool TryGetVFSPath(INode node, [NotNullWhen(true)] out VFSPath? vfsPath)
    {
        vfsPath = null;
        return node is ICNode or IFNode { Facet: FsFacetData.Facet } && VFSNodePaths.TryToVFSPath(node.Path.ToCnodePath(), out vfsPath);
    }

    /// <returns>The native path of the node, see <see cref="TryGetVFSPath"/>, or <c>null</c>, eg. for the root on Windows.</returns>
    public static string? GetNativePath(INode node)
    {
        return TryGetVFSPath(node, out var vfsPath) ? vfsPath.ToNativePath() : null;
    }
}
