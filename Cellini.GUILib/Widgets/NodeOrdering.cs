using Cellini.Core.NodeGraphR2;
using Cellini.Core.NodeGraphR2.FileSystem;

namespace Cellini.GUILib.Widgets;

/// <summary>
/// Explorer-like ordering: containers first, then by name, ignoring case.
/// </summary>
/// <remarks>Orders by node name rather than display name, so drives keep their letter order (<c>C:</c> before <c>D:</c>) regardless of their labels.</remarks>
public static class NodeOrdering
{
    public static IEnumerable<T> OrderForDisplay<T>(IEnumerable<T> nodes) where T : INode
    {
        return nodes
            .OrderByDescending(node => FsNodes.IsContainer(node))
            .ThenBy(node => node.Name, StringComparer.OrdinalIgnoreCase);
    }
}
