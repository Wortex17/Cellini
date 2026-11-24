using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Cellini.Core.Paths;

namespace Cellini.Core.VFS;

/// <summary>
/// Converts between native file system paths and <c>vfs://</c> node paths.
/// </summary>
/// <remarks>
/// Windows: <c>C:\dir\a.txt</c> is <c>vfs:///C:/dir/a.txt</c>, the root lists the drives.
/// Linux: <c>/home/me</c> is <c>vfs:///home/me</c>, the root is <c>/</c>.
/// </remarks>
public static class VFSPaths
{
    public const string Scheme = "vfs";

    public static NodePath RootPath { get; } = NodePath.CreateRoot(Scheme);

    /// <returns>The node path for an absolute native path. Relative native paths are not supported.</returns>
    public static bool TryFromNativePath(string nativePath, [NotNullWhen(true)] out NodePath? path)
    {
        path = null;
        if (string.IsNullOrWhiteSpace(nativePath) || !Path.IsPathFullyQualified(nativePath))
            return false;

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(nativePath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        // TODO Support UNC paths (\\server\share) via the authority
        if (OperatingSystem.IsWindows() && fullPath.StartsWith(@"\\", StringComparison.Ordinal))
            return false;

        var separators = OperatingSystem.IsWindows() ? new[] { '\\', '/' } : ['/'];
        var segments = fullPath.Split(separators, StringSplitOptions.RemoveEmptyEntries)
            .Select(name => new NodePathSegment(name))
            .ToImmutableArray();
        // Drive letters are upper case in canonical paths
        if (OperatingSystem.IsWindows() && segments.Length > 0)
            segments = segments.SetItem(0, new NodePathSegment(segments[0].Name.ToUpperInvariant()));

        path = new NodePath(Scheme, "", segments);
        return true;
    }

    /// <returns>The native path, or <c>null</c> for the root on Windows, paths of other schemes and paths with Facet steps.</returns>
    public static string? ToNativePath(NodePath path)
    {
        if (path.Scheme != Scheme || path.Authority.Length > 0 || path.Segments.Any(segment => segment.IsFacetStep))
            return null;

        if (!OperatingSystem.IsWindows())
            return "/" + string.Join('/', path.Segments.Select(segment => segment.Name));

        if (path.IsRoot)
            return null;
        // 'C:' alone is the current directory on drive C, 'C:\' is its root
        return path.Segments.Length == 1
            ? path.Segments[0].Name + @"\"
            : string.Join('\\', path.Segments.Select(segment => segment.Name));
    }
}
