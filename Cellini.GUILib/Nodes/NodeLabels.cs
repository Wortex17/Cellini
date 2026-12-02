using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;

namespace Cellini.GUILib.Nodes;

/// <summary>
/// The names to show for nodes and paths, eg. <c>Local Disk (C:)</c> for <c>node:///C:</c>.
/// </summary>
/// <remarks>Names cnodes after their entry data, as the file browser does, see <see cref="EntryNodes"/>. Other paradigms may name them after other Facets.</remarks>
public static class NodeLabels
{
    /// <returns>The root's name given by the graph, else see <see cref="GetDataDisplayName"/></returns>
    public static string GetDisplayName(INode node, INodeGraph graph)
    {
        return node is ICNode { Path.IsRoot: true } ? graph.RootDisplayName : GetDataDisplayName(node);
    }

    /// <returns>The display name of an fnode's data or of a cnode's entry data, eg. <c>fs</c> or <c>archive</c>, else the node's name</returns>
    public static string GetDataDisplayName(INode node)
    {
        return node is IFNode fnode ? fnode.Data.DisplayName : EntryNodes.GetEntryData(node)?.DisplayName ?? node.Name;
    }

    /// <returns>The display name of the known node at <paramref name="path"/>, else its last step, eg. <c>a.zip:archive:</c></returns>
    public static string GetLabel(NodePath path, INodeGraph graph)
    {
        if (graph.TryGetNode(path) is { } node)
            return GetDisplayName(node, graph);
        return path.IsRoot ? graph.RootDisplayName : path.Steps[^1].ToString();
    }
}
