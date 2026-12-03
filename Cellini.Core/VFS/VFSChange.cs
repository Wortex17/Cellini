namespace Cellini.Core.VFS;

/// <summary>
/// A change within a watched folder, see <see cref="IVirtualFileSystem.Subscribe"/>.
/// </summary>
/// <param name="FolderPath">The watched folder: the folder of a folder subscription, or the folder of the file of a file subscription.</param>
/// <param name="Name">The name of the changed entry within the folder, <c>null</c> for <see cref="VFSChangeKind.Unknown"/>. The new name for <see cref="VFSChangeKind.Renamed"/>.</param>
/// <param name="OldName">The previous name for <see cref="VFSChangeKind.Renamed"/>, <c>null</c> otherwise.</param>
/// <remarks>
/// Watchers do not always report a rename as such, eg. a move out of a watched folder is reported as <see cref="VFSChangeKind.Deleted"/>.
/// </remarks>
public sealed record VFSChange(VFSPath FolderPath, VFSChangeKind Kind, string? Name, string? OldName = null);
