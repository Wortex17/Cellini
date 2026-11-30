namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Whether the children of a cnode or an fnode have been listed. Separate from materialization.
/// </summary>
public enum ChildrenListingState
{
    /// <summary>Never listed. The known children, if any, came from materializing.</summary>
    NotListed,
    /// <summary>Being listed for the first time.</summary>
    Listing,
    /// <summary>Being listed again. The children of the last listing stay in place until the new list is applied.</summary>
    Relisting,
    /// <summary>Partly listed, while the rest still streams in. Does not occur yet, as listings do not stream.</summary>
    PartiallyListed,
    Listed,
    /// <summary>The last listing failed, see the children error of the node. Children of an earlier listing stay in place.</summary>
    Failed,
}
