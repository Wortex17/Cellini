namespace Cellini.Core.Nodes;

/// <summary>
/// How a visitor currently uses a node. Reported to the <see cref="Store.INodeStore"/>, which drives discovery from it.
/// </summary>
/// <remarks>
/// Visitors only report the nodes they use. Which nodes are seen, ie. the children and ancestors of these, is up to the store;
/// visitors never report what they show on screen. See docs/FacetBrowserDesign.md.
/// </remarks>
public enum NodeViewState
{
    /// <summary>The node is the visitor's current location. Its children get discovered and observed.</summary>
    Visited,
    /// <summary>The node's children are shown, eg. an open tree branch. Its children get discovered and observed.</summary>
    Expanded,
}
