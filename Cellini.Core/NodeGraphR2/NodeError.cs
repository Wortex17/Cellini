namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Why a node could not be listed or materialized, or why its facet data is incomplete. Immutable.
/// </summary>
/// <param name="Message">Technical detail for users, eg. the message of the underlying exception.</param>
public sealed record NodeError(NodeErrorKind Kind, string Message)
{
    /// <returns>The error matching the exception, so providers may simply throw the usual IO exceptions.</returns>
    public static NodeError FromException(Exception exception)
    {
        var kind = exception switch
        {
            UnauthorizedAccessException => NodeErrorKind.AccessDenied,
            FileNotFoundException or DirectoryNotFoundException => NodeErrorKind.NotFound,
            DriveNotFoundException => NodeErrorKind.NotFound,
            // ERROR_NOT_READY, eg. a card reader or optical drive without medium
            IOException { HResult: unchecked((int)0x80070015) } => NodeErrorKind.Unavailable,
            PathTooLongException or ArgumentException or NotSupportedException => NodeErrorKind.InvalidPath,
            _ => NodeErrorKind.Failed,
        };
        return new NodeError(kind, exception.Message);
    }
}
