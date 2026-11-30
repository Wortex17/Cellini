namespace Cellini.Core.NodeGraphR2;

public enum NodeErrorKind
{
    /// <summary>The node does not exist (anymore), or no provider gives a Facet for it. Comparable to HTTP 404.</summary>
    NotFound,
    /// <summary>The node exists, but may not be accessed. Comparable to HTTP 403.</summary>
    AccessDenied,
    /// <summary>The address is malformed or not supported. Comparable to HTTP 400.</summary>
    InvalidPath,
    /// <summary>The node is temporarily not available, eg. a drive without medium. Comparable to HTTP 503.</summary>
    Unavailable,
    /// <summary>Any other failure. Comparable to HTTP 500.</summary>
    Failed,
}
