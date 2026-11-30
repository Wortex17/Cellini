using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Cellini.Core.Text;

namespace Cellini.Core.VFS;

/// <summary>
/// Absolute, unified path of the VFS, eg. <c>vfs:///C:/dir/a.txt</c>, <c>vfs:///home/me</c> or <c>vfs://server/share/dir</c>.
/// Independent of node paths.
/// </summary>
/// <remarks>
/// Immutable. Compares authority and segments ordinally, ie. case-sensitively, as the VFS returns the actual casing of names.
/// The empty authority is the local machine, a host name is a network share.
/// Keeps the shape of the native paths of its system, so a path is only meaningful on the machine it was made on.
/// Names percent-encode only <c>%</c>, <c>/</c>, <c>?</c>, <c>#</c> and control characters, so paths stay readable.
/// Never contains <c>.</c> or <c>..</c>, they are resolved when parsing.
/// </remarks>
public sealed class VFSPath : IEquatable<VFSPath>
{
    public const string Scheme = "vfs";

    /// <returns>The root of the local machine, <c>vfs:///</c>. Lists the drives on Windows, is <c>/</c> on Linux.</returns>
    public static VFSPath Root { get; } = new("", []);

    /// <returns>The flavor of the operating system Cellini runs on.</returns>
    public static VFSPathFlavor CurrentFlavor => OperatingSystem.IsWindows() ? VFSPathFlavor.Windows : VFSPathFlavor.Unix;

    /// <returns>The host of a network share, or empty for the local machine.</returns>
    public string Authority { get; }

    /// <returns>The decoded names, from the root down.</returns>
    public ImmutableArray<string> Segments { get; }

    public bool IsRoot => Segments.IsEmpty;

    /// <returns>The path without its last segment, or <c>null</c> for a root.</returns>
    public VFSPath? Parent => IsRoot ? null : new VFSPath(Authority, Segments.RemoveAt(Segments.Length - 1));

    /// <returns>The last segment, or <c>null</c> for a root.</returns>
    public string? Name => IsRoot ? null : Segments[^1];

    /// <exception cref="ArgumentException">When <paramref name="authority"/> contains <c>/</c>, <c>\</c>, <c>%</c>, <c>?</c> or <c>#</c>.</exception>
    /// <exception cref="ArgumentException">When a segment is empty, <c>.</c> or <c>..</c>, or contains <c>/</c>.</exception>
    public VFSPath(string authority, ImmutableArray<string> segments)
    {
        if (authority.AsSpan().IndexOfAny(InvalidAuthorityCharacters) >= 0)
            throw new ArgumentException($"The authority '{authority}' must be a plain host name without any of '{InvalidAuthorityCharacters}'.", nameof(authority));
        segments = segments.IsDefault ? [] : segments;
        foreach (var segment in segments)
        {
            if (!IsValidName(segment))
                throw new ArgumentException($"'{segment}' is not a valid name in a VFS path. Names must not be empty, '.' or '..', and must not contain '/'.", nameof(segments));
        }

        Authority = authority;
        Segments = segments;
    }

    /// <returns>The root of the given authority, eg. <c>vfs://server/</c>, or <see cref="Root"/> for the empty authority.</returns>
    public static VFSPath CreateRoot(string authority) => authority.Length == 0 ? Root : new VFSPath(authority, []);

    /// <returns>A new path with the child <paramref name="name"/> appended.</returns>
    /// <exception cref="ArgumentException">When <paramref name="name"/> is empty, <c>.</c> or <c>..</c>, or contains <c>/</c>.</exception>
    public VFSPath Combine(string name) => new(Authority, Segments.Add(name));

    /// <returns>Whether this path is <paramref name="other"/> or one of its ancestors.</returns>
    public bool IsAncestorOrSelfOf(VFSPath other)
    {
        if (Authority != other.Authority || Segments.Length > other.Segments.Length)
            return false;
        for (var index = 0; index < Segments.Length; index++)
        {
            if (Segments[index] != other.Segments[index])
                return false;
        }
        return true;
    }

    /// <exception cref="FormatException">When <paramref name="text"/> is not a valid VFS path. The message names the problem.</exception>
    public static VFSPath Parse(string text, VFSPathFlavor? flavor = null)
    {
        return TryParse(text, out var path, out var error, flavor) ? path : throw new FormatException(error);
    }

    public static bool TryParse(string text, [NotNullWhen(true)] out VFSPath? path, VFSPathFlavor? flavor = null) => TryParse(text, out path, out _, flavor);

    /// <summary>
    /// Parses the text form, eg. <c>vfs:///C:/dir/50%25 off.txt</c>.
    /// Resolves <c>.</c> and <c>..</c>, drops a trailing <c>/</c> and, for <see cref="VFSPathFlavor.Windows"/>, writes drive letters in upper case.
    /// </summary>
    public static bool TryParse(string text, [NotNullWhen(true)] out VFSPath? path, [NotNullWhen(false)] out string? error, VFSPathFlavor? flavor = null)
    {
        path = null;
        const string prefix = Scheme + "://";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            error = $"'{text}' does not start with '{prefix}'.";
            return false;
        }
        if (text.IndexOfAny(['?', '#']) >= 0)
        {
            error = $"'{text}' contains a query or fragment, which VFS paths do not support. Encode '?' and '#' in names as %3F and %23.";
            return false;
        }

        var remainder = text[prefix.Length..];
        var pathStartIndex = remainder.IndexOf('/');
        var authority = pathStartIndex < 0 ? remainder : remainder[..pathStartIndex];
        if (authority.AsSpan().IndexOfAny(InvalidAuthorityCharacters) >= 0)
        {
            error = $"'{authority}' in '{text}' is not a valid authority.";
            return false;
        }

        var pathText = pathStartIndex < 0 ? "" : remainder[(pathStartIndex + 1)..];
        // Drop a trailing slash, eg. 'vfs:///C:/dir/'
        if (pathText.EndsWith('/'))
            pathText = pathText[..^1];

        var segments = new List<string>();
        if (pathText.Length > 0)
        {
            foreach (var segmentText in pathText.Split('/'))
            {
                if (segmentText.Length == 0)
                {
                    error = $"'{text}' contains an empty segment.";
                    return false;
                }
                if (TryResolveDotSegment(segments, segmentText, minimumCount: 0))
                    continue;
                if (!PercentEncoding.TryDecode(segmentText, out var name) || !IsValidName(name))
                {
                    error = $"'{segmentText}' in '{text}' is not a valid segment.";
                    return false;
                }
                segments.Add(name);
            }
        }

        if ((flavor ?? CurrentFlavor) == VFSPathFlavor.Windows && authority.Length == 0 && segments.Count > 0 && IsDriveName(segments[0]))
            segments[0] = segments[0].ToUpperInvariant();

        path = new VFSPath(authority, [.. segments]);
        error = null;
        return true;
    }

    /// <summary>
    /// Converts a native path, eg. one pasted by the user, into a VFS path.
    /// Removes surrounding quotes and whitespace, accepts <c>file://</c> URIs and resolves <c>.</c> and <c>..</c>.
    /// </summary>
    /// <returns>Whether <paramref name="nativePath"/> is an absolute path of the <paramref name="flavor"/>. Relative paths are not supported.</returns>
    public static bool TryFromNativePath(string nativePath, [NotNullWhen(true)] out VFSPath? path, VFSPathFlavor? flavor = null)
    {
        path = null;
        var effectiveFlavor = flavor ?? CurrentFlavor;
        var text = RemoveSurroundingQuotes(nativePath.Trim());
        if (text.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && !TryConvertFileUri(text, effectiveFlavor, out text))
            return false;

        return effectiveFlavor == VFSPathFlavor.Windows
            ? TryFromWindowsPath(text, out path)
            : TryFromUnixPath(text, out path);
    }

    /// <returns>
    /// The native path, eg. <c>C:\dir\a.txt</c>, <c>\\server\share</c> or <c>/home/me</c>,
    /// or <c>null</c> if the path has none, eg. the root on Windows or a network share on Linux.
    /// </returns>
    public string? ToNativePath(VFSPathFlavor? flavor = null)
    {
        if ((flavor ?? CurrentFlavor) == VFSPathFlavor.Unix)
            return Authority.Length > 0 ? null : "/" + string.Join('/', Segments);

        if (Authority.Length > 0)
            return IsRoot ? @"\\" + Authority : @"\\" + Authority + @"\" + string.Join('\\', Segments);
        if (IsRoot || !IsDriveName(Segments[0]))
            return null;
        // 'C:' alone is the current directory on drive C, 'C:\' is its root
        return Segments.Length == 1 ? Segments[0] + @"\" : string.Join('\\', Segments);
    }

    public bool Equals(VFSPath? other)
    {
        return other is not null && Authority == other.Authority && Segments.SequenceEqual(other.Segments);
    }

    public override bool Equals(object? obj) => obj is VFSPath other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Authority);
        foreach (var segment in Segments)
            hash.Add(segment);
        return hash.ToHashCode();
    }

    public static bool operator ==(VFSPath? left, VFSPath? right) => left?.Equals(right) ?? right is null;

    public static bool operator !=(VFSPath? left, VFSPath? right) => !(left == right);

    /// <returns>The text form, eg. <c>vfs:///C:/dir/50%25 off.txt</c>.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder();
        builder.Append(Scheme).Append("://").Append(Authority).Append('/');
        for (var index = 0; index < Segments.Length; index++)
        {
            if (index > 0)
                builder.Append('/');
            PercentEncoding.AppendEncoded(builder, Segments[index]);
        }
        return builder.ToString();
    }

    private static bool IsValidName(string name) => name.Length > 0 && name is not ("." or "..") && !name.Contains('/');

    private static bool IsDriveName(string name) => name.Length == 2 && char.IsAsciiLetter(name[0]) && name[1] == ':';

    /// <returns>Whether <paramref name="segment"/> was <c>.</c> or <c>..</c> and has been applied to <paramref name="segments"/>.</returns>
    private static bool TryResolveDotSegment(List<string> segments, string segment, int minimumCount)
    {
        if (segment == ".")
            return true;
        if (segment != "..")
            return false;
        // Like RFC 3986 and the native APIs, '..' never goes above the root
        if (segments.Count > minimumCount)
            segments.RemoveAt(segments.Count - 1);
        return true;
    }

    private static string RemoveSurroundingQuotes(string text)
    {
        if (text.Length >= 2 && text[0] == text[^1] && text[0] is '"' or '\'')
            return text[1..^1].Trim();
        return text;
    }

    /// <summary>
    /// Turns <c>file:///C:/dir/a%20b.txt</c> into <c>C:/dir/a b.txt</c>, <c>file://server/share</c> into <c>//server/share</c>
    /// and <c>file:///home/me</c> into <c>/home/me</c>.
    /// </summary>
    private static bool TryConvertFileUri(string uri, VFSPathFlavor flavor, out string nativePath)
    {
        nativePath = "";
        const string prefix = "file://";
        if (!uri.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return false;

        var remainder = uri[prefix.Length..];
        var pathStartIndex = remainder.IndexOf('/');
        var authority = pathStartIndex < 0 ? remainder : remainder[..pathStartIndex];
        var pathText = pathStartIndex < 0 ? "/" : remainder[pathStartIndex..];
        if (!PercentEncoding.TryDecode(pathText, out var decodedPath))
            return false;

        if (authority.Length > 0 && !authority.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            nativePath = "//" + authority + decodedPath;
            return true;
        }

        // 'file:///C:/dir' carries the drive after the leading slash
        nativePath = flavor == VFSPathFlavor.Windows && decodedPath.Length >= 3 && IsDriveName(decodedPath[1..3]) ? decodedPath[1..] : decodedPath;
        return true;
    }

    private static bool TryFromWindowsPath(string text, [NotNullWhen(true)] out VFSPath? path)
    {
        path = null;
        // Long path and device prefixes are not supported yet
        if (text.StartsWith(@"\\?\", StringComparison.Ordinal) || text.StartsWith(@"\\.\", StringComparison.Ordinal))
            return false;

        var names = text.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        var isUncPath = text.StartsWith(@"\\", StringComparison.Ordinal) || text.StartsWith("//", StringComparison.Ordinal);
        if (isUncPath)
        {
            if (names.Length == 0)
                return false;
            return TryCreate(names[0], names[1..], minimumCount: 1, out path);
        }

        // Only fully qualified drive paths, ie. 'C:\' and below. 'C:' and 'C:dir' are relative to the current directory of drive C
        if (text.Length < 3 || !IsDriveName(text[..2]) || text[2] is not ('\\' or '/'))
            return false;
        names[0] = names[0].ToUpperInvariant();
        return TryCreate("", names, minimumCount: 1, out path);
    }

    private static bool TryFromUnixPath(string text, [NotNullWhen(true)] out VFSPath? path)
    {
        path = null;
        if (!text.StartsWith('/'))
            return false;
        return TryCreate("", text.Split('/', StringSplitOptions.RemoveEmptyEntries), minimumCount: 0, out path);
    }

    /// <param name="minimumCount">The number of leading names that <c>..</c> does not remove, eg. the drive or the share.</param>
    private static bool TryCreate(string authority, string[] names, int minimumCount, [NotNullWhen(true)] out VFSPath? path)
    {
        path = null;
        if (authority.AsSpan().IndexOfAny(InvalidAuthorityCharacters) >= 0)
            return false;

        var segments = new List<string>(names.Length);
        foreach (var name in names)
        {
            if (segments.Count >= minimumCount && TryResolveDotSegment(segments, name, minimumCount))
                continue;
            if (!IsValidName(name))
                return false;
            segments.Add(name);
        }
        path = new VFSPath(authority, [.. segments]);
        return true;
    }

    // A const, as static fields initialize after Root, which already needs it
    private const string InvalidAuthorityCharacters = @"/\%?#";
}
