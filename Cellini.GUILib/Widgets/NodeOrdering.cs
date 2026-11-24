using Cellini.Core.Nodes;

namespace Cellini.GUILib.Widgets;

/// <summary>
/// Explorer-like ordering: containers first, then by path segment, ignoring case.
/// </summary>
/// <remarks>Orders by segment rather than display name, so drives keep their letter order (<c>C:</c> before <c>D:</c>) regardless of their labels.</remarks>
public static class NodeOrdering
{
    public static IEnumerable<Node> OrderForDisplay(IEnumerable<Node> nodes)
    {
        return nodes
            .OrderByDescending(node => node.Attributes.IsContainer)
            .ThenBy(node => node.Path.LastSegment?.Name ?? "", StringComparer.OrdinalIgnoreCase);
    }
}
