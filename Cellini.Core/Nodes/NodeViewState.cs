namespace Cellini.Core.Nodes;

/// <summary>
/// How a visitor currently uses a node. Reported to the <see cref="Store.INodeStore"/>, which drives discovery from it.
/// </summary>
public enum NodeViewState
{
    /// <summary>The node is the visitor's current location. Its children get discovered and observed.</summary>
    Visited,
    /// <summary>The node's children are shown, eg. an open tree branch. Its children get discovered and observed.</summary>
    Expanded,
    /// <summary>The node is displayed, eg. a row in a list. No discovery beyond what is already known.</summary>
    Seen,
}
