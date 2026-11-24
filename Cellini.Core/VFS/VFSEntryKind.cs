namespace Cellini.Core.VFS;

public enum VFSEntryKind
{
    File,
    Directory,
    /// <summary>
    /// A drive listed by the Windows root, eg. <c>C:</c>. Contains files and directories like a directory.
    /// </summary>
    Drive,
}
