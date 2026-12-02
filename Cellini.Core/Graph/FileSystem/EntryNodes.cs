namespace Cellini.Core.Graph.FileSystem;

/// <summary>
/// Reads nodes as file-like entries (<see cref="IEntryFacetData"/>), for the file browser paradigm: on disk through <c>fs</c>,
/// in private trees through the Facet of the tree, eg. <c>archive</c>.
/// </summary>
public static class EntryNodes
{
    /// <returns>
    /// The entry data of an fnode itself; of a cnode in a private tree, the data of its fnode of that tree's Facet;
    /// of a canonical cnode, the data of its <c>fs</c> fnode. <c>null</c> if that data is no entry, or missing, eg. for the virtual root.
    /// </returns>
    public static IEntryFacetData? GetEntryData(INode node)
    {
        return node switch
        {
            IFNode fnode => fnode.Data as IEntryFacetData,
            ICNode cnode => cnode.GetFNode(GetEntryFacet(cnode))?.Data as IEntryFacetData,
            _ => null,
        };
    }

    /// <returns>Whether the node is a container entry, eg. a folder, drive or archive folder, or the root <c>node:///</c>, which lists the drives on Windows.</returns>
    public static bool IsContainer(INode node)
    {
        return GetEntryData(node)?.IsContainer ?? node is ICNode { Path.IsRoot: true };
    }

    /// <returns>
    /// The path to show when entering the node: for a cnode in a private tree its fnode of that tree's Facet, which lists the children,
    /// eg. <c>a.zip:archive:/sub</c> for the cnode <c>a.zip:archive:/sub::</c>, else the node's own path.
    /// </returns>
    public static NodePath GetEnterPath(INode node)
    {
        return node is ICNode { Parent: IFNode tree } cnode ? cnode.Path.SwitchContext(tree.Facet) : node.Path;
    }

    /// <returns>The Facet whose fnode describes the cnode as an entry: the Facet of the private tree it is in, else <c>fs</c>.</returns>
    public static string GetEntryFacet(ICNode cnode) => cnode.Parent is IFNode tree ? tree.Facet : FsFacetData.Facet;
}
