using System.IO.Abstractions;

namespace Cellini.Core.Sessions;

/// <summary>
/// Lock files a runtime keeps open, so the OS releases them when the process dies. A lock file no process holds is stale.
/// See design/UserPreferences.md, "Several runtimes" and "Temporary sessions".
/// </summary>
internal static class LockFiles
{
    /// <returns>The open lock, held by this runtime alone; <c>null</c> if another one holds it</returns>
    public static FileSystemStream? TryOpenExclusive(IFileSystem fileSystem, string lockPath)
    {
        try
        {
            fileSystem.Directory.CreateDirectory(fileSystem.Path.GetDirectoryName(lockPath)!);
            return fileSystem.FileStream.New(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException exception) when (exception is not FileNotFoundException and not DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Creates the lock file in one atomic call and holds it open, shared with other runtimes of the same session
    /// </summary>
    /// <exception cref="IOException">When it exists already.</exception>
    public static FileSystemStream CreateShared(IFileSystem fileSystem, string lockPath)
    {
        fileSystem.Directory.CreateDirectory(fileSystem.Path.GetDirectoryName(lockPath)!);
        return fileSystem.FileStream.New(lockPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite);
    }

    /// <summary>
    /// Opens an existing lock file shared with other runtimes of the same session
    /// </summary>
    /// <returns>The open lock; <c>null</c> if another runtime holds it exclusively, eg. while cleaning it up</returns>
    public static FileSystemStream? TryOpenShared(IFileSystem fileSystem, string lockPath)
    {
        try
        {
            return fileSystem.FileStream.New(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
        }
        catch (IOException exception) when (exception is not FileNotFoundException and not DirectoryNotFoundException)
        {
            return null;
        }
    }
}
