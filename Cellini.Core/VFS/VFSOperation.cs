namespace Cellini.Core.VFS;

/// <summary>
/// A read of the VFS that is going on right now. Immutable snapshot, see <see cref="IVirtualFileSystem.GetOngoingOperations"/>.
/// </summary>
/// <param name="Id">Unique within the VFS, so log entries of one operation can be matched.</param>
public sealed record VFSOperation(long Id, VFSOperationKind Kind, VFSPath Path, VFSReason Reason, DateTimeOffset StartTime);
