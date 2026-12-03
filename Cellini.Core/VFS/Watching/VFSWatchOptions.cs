using System.IO.Abstractions;

namespace Cellini.Core.VFS.Watching;

/// <summary>
/// How much the VFS may watch at once. Set when the runtime is built, eg. by registering an instance before the host is built.
/// </summary>
/// <param name="MaxWatcherCount">
/// The most watchers running at once. Beyond it, the watchers of the lowest priority go dormant, see <see cref="VFSWatchPriority"/>.
/// </param>
public sealed record VFSWatchOptions(int MaxWatcherCount)
{
    /// <returns>
    /// The default of the running platform: on Linux a quarter of <c>fs.inotify.max_user_watches</c>, as other programs need watches too,
    /// elsewhere <see cref="FallbackMaxWatcherCount"/>.
    /// </returns>
    public static VFSWatchOptions CreateDefault(IFileSystem fileSystem)
    {
        if (OperatingSystem.IsLinux() && TryReadInotifyLimit(fileSystem, out var limit))
            return new VFSWatchOptions(Math.Max(MinMaxWatcherCount, limit / 4));
        return new VFSWatchOptions(FallbackMaxWatcherCount);
    }

    /// <summary>
    /// The default where the platform tells no limit, eg. on Windows, where each watcher costs a handle and a buffer
    /// </summary>
    public const int FallbackMaxWatcherCount = 1024;

    private const int MinMaxWatcherCount = 64;
    private const string InotifyLimitPath = "/proc/sys/fs/inotify/max_user_watches";

    private static bool TryReadInotifyLimit(IFileSystem fileSystem, out int limit)
    {
        limit = 0;
        try
        {
            return fileSystem.File.Exists(InotifyLimitPath) && int.TryParse(fileSystem.File.ReadAllText(InotifyLimitPath).Trim(), out limit) && limit > 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
