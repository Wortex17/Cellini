namespace Cellini.Core.VFS;

/// <summary>
/// The kinds of reads, one per member of <see cref="IVFSReader"/>.
/// </summary>
public enum VFSOperationKind
{
    List,
    GetEntry,
    ReadHeader,
    /// <summary>
    /// An open stream, ongoing until it is disposed.
    /// </summary>
    OpenRead,
}
