using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Cellini.Core.Paths;

/// <summary>
/// Canonical, stable address of a node, modelled on the <c>file</c> URI scheme (RFC 8089).
/// Eg. <c>vfs:///C:/dir/a.zip/:archive/sub</c> or <c>vfs:///home/me</c>.
/// </summary>
/// <remarks>
/// Immutable. Compares scheme case-insensitively, authority and segments ordinally.
/// Name segments percent-encode <c>%</c>, <c>/</c>, <c>?</c>, <c>#</c>, control characters and a leading <c>:</c>.
/// A segment starting with an unencoded <c>:</c> is a Facet step.
/// </remarks>
public sealed class NodePath : IEquatable<NodePath>
{
    public string Scheme { get; }

    /// <returns>The authority, empty for local paths. Reserved for network locations.</returns>
    public string Authority { get; }

    public ImmutableArray<NodePathSegment> Segments { get; }

    public bool IsRoot => Segments.IsEmpty;

    /// <returns>The path without its last segment, or <c>null</c> for a root path.</returns>
    public NodePath? Parent => IsRoot ? null : new NodePath(Scheme, Authority, Segments.RemoveAt(Segments.Length - 1));

    /// <returns>The last segment, or <c>null</c> for a root path.</returns>
    public NodePathSegment? LastSegment => IsRoot ? null : Segments[^1];

    public NodePath(string scheme, string authority, ImmutableArray<NodePathSegment> segments)
    {
        if (!IsValidScheme(scheme))
            throw new ArgumentException($"'{scheme}' is not a valid scheme. Schemes start with a letter, followed by letters, digits, '+', '-' or '.'.", nameof(scheme));
        if (authority.Contains('/'))
            throw new ArgumentException($"The authority '{authority}' must not contain '/'.", nameof(authority));
        foreach (var segment in segments)
        {
            if (string.IsNullOrEmpty(segment.Name))
                throw new ArgumentException("Path segments must not be empty.", nameof(segments));
        }

        Scheme = scheme.ToLowerInvariant();
        Authority = authority;
        Segments = segments.IsDefault ? [] : segments;
    }

    public static NodePath CreateRoot(string scheme, string authority = "") => new(scheme, authority, []);

    /// <returns>A new path with a child name appended.</returns>
    public NodePath Append(string name) => new(Scheme, Authority, Segments.Add(new NodePathSegment(name)));

    /// <returns>A new path with a Facet step appended.</returns>
    public NodePath AppendFacet(string facetName) => new(Scheme, Authority, Segments.Add(new NodePathSegment(facetName, IsFacetStep: true)));

    /// <returns>The ancestor (or this path itself) with the first <paramref name="segmentCount"/> segments.</returns>
    /// <exception cref="ArgumentOutOfRangeException">When <paramref name="segmentCount"/> is negative or exceeds <see cref="Segments"/>.</exception>
    public NodePath Truncate(int segmentCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(segmentCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(segmentCount, Segments.Length);
        return segmentCount == Segments.Length ? this : new NodePath(Scheme, Authority, Segments[..segmentCount]);
    }

    /// <returns>Whether this path is <paramref name="other"/> or one of its ancestors.</returns>
    public bool IsAncestorOrSelfOf(NodePath other)
    {
        if (!HasSameRoot(other) || Segments.Length > other.Segments.Length)
            return false;
        for (var index = 0; index < Segments.Length; index++)
        {
            if (Segments[index] != other.Segments[index])
                return false;
        }
        return true;
    }

    /// <summary>
    /// Replaces the <paramref name="oldAncestor"/> part of this path with <paramref name="newAncestor"/>, eg. to follow a renamed folder.
    /// </summary>
    /// <returns>The rebased path, or this path unchanged if <paramref name="oldAncestor"/> is neither this path nor one of its ancestors.</returns>
    public NodePath Rebase(NodePath oldAncestor, NodePath newAncestor)
    {
        if (!oldAncestor.IsAncestorOrSelfOf(this))
            return this;
        return new NodePath(newAncestor.Scheme, newAncestor.Authority, newAncestor.Segments.AddRange(Segments[oldAncestor.Segments.Length..]));
    }

    /// <exception cref="FormatException">When <paramref name="text"/> is not a valid path. The message names the problem.</exception>
    public static NodePath Parse(string text)
    {
        return TryParse(text, out var path, out var error) ? path : throw new FormatException(error);
    }

    public static bool TryParse(string text, [NotNullWhen(true)] out NodePath? path) => TryParse(text, out path, out _);

    public static bool TryParse(string text, [NotNullWhen(true)] out NodePath? path, [NotNullWhen(false)] out string? error)
    {
        path = null;
        var schemeSeparatorIndex = text.IndexOf("://", StringComparison.Ordinal);
        if (schemeSeparatorIndex <= 0)
        {
            error = $"'{text}' has no scheme, expected eg. 'vfs:///...'.";
            return false;
        }

        var scheme = text[..schemeSeparatorIndex];
        if (!IsValidScheme(scheme))
        {
            error = $"'{scheme}' is not a valid scheme.";
            return false;
        }

        var remainder = text[(schemeSeparatorIndex + 3)..];
        var pathStartIndex = remainder.IndexOf('/');
        var authority = pathStartIndex < 0 ? remainder : remainder[..pathStartIndex];
        var pathText = pathStartIndex < 0 ? "" : remainder[(pathStartIndex + 1)..];
        if (authority.IndexOfAny(['?', '#']) >= 0 || pathText.IndexOfAny(['?', '#']) >= 0)
        {
            error = $"'{text}' contains a query or fragment, which node paths do not support. Encode '?' and '#' in names as %3F and %23.";
            return false;
        }

        // Allow a trailing slash, eg. 'vfs:///C:/'
        if (pathText.EndsWith('/'))
            pathText = pathText[..^1];

        var segments = ImmutableArray.CreateBuilder<NodePathSegment>();
        if (pathText.Length > 0)
        {
            foreach (var segmentText in pathText.Split('/'))
            {
                if (segmentText.Length == 0)
                {
                    error = $"'{text}' contains an empty segment.";
                    return false;
                }

                var isFacetStep = segmentText[0] == ':';
                var encodedName = isFacetStep ? segmentText[1..] : segmentText;
                if (!TryDecode(encodedName, out var name) || name.Length == 0)
                {
                    error = $"'{segmentText}' in '{text}' is not a valid segment.";
                    return false;
                }
                segments.Add(new NodePathSegment(name, isFacetStep));
            }
        }

        path = new NodePath(scheme, authority, segments.ToImmutable());
        error = null;
        return true;
    }

    public bool Equals(NodePath? other)
    {
        return other is not null && HasSameRoot(other) && Segments.SequenceEqual(other.Segments);
    }

    public override bool Equals(object? obj) => obj is NodePath other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Scheme);
        hash.Add(Authority);
        foreach (var segment in Segments)
            hash.Add(segment);
        return hash.ToHashCode();
    }

    public static bool operator ==(NodePath? left, NodePath? right) => left?.Equals(right) ?? right is null;

    public static bool operator !=(NodePath? left, NodePath? right) => !(left == right);

    /// <returns>The canonical text form, eg. <c>vfs:///C:/dir</c>.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder();
        builder.Append(Scheme).Append("://").Append(Authority).Append('/');
        for (var index = 0; index < Segments.Length; index++)
        {
            if (index > 0)
                builder.Append('/');
            var segment = Segments[index];
            if (segment.IsFacetStep)
                builder.Append(':');
            AppendEncoded(builder, segment.Name, encodeLeadingColon: !segment.IsFacetStep);
        }
        return builder.ToString();
    }

    private bool HasSameRoot(NodePath other) => Scheme == other.Scheme && Authority == other.Authority;

    private static bool IsValidScheme(string scheme)
    {
        if (scheme.Length == 0 || !char.IsAsciiLetter(scheme[0]))
            return false;
        foreach (var character in scheme)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('+' or '-' or '.'))
                return false;
        }
        return true;
    }

    private static void AppendEncoded(StringBuilder builder, string name, bool encodeLeadingColon)
    {
        Span<byte> utf8Buffer = stackalloc byte[4];
        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            var mustEncode = character is '%' or '/' or '?' or '#' || char.IsControl(character) || (index == 0 && encodeLeadingColon && character == ':');
            if (!mustEncode)
            {
                builder.Append(character);
                continue;
            }

            // Characters we encode are all single UTF-16 units; encode their UTF-8 bytes
            var byteCount = Encoding.UTF8.GetBytes([character], utf8Buffer);
            foreach (var value in utf8Buffer[..byteCount])
                builder.Append('%').Append(value.ToString("X2"));
        }
    }

    private static bool TryDecode(string encoded, out string decoded)
    {
        decoded = encoded;
        if (!encoded.Contains('%'))
            return true;

        var bytes = new List<byte>();
        var builder = new StringBuilder();
        for (var index = 0; index < encoded.Length; index++)
        {
            if (encoded[index] == '%')
            {
                if (index + 2 >= encoded.Length || !byte.TryParse(encoded.AsSpan(index + 1, 2), System.Globalization.NumberStyles.HexNumber, null, out var value))
                    return false;
                bytes.Add(value);
                index += 2;
                continue;
            }

            FlushBytes();
            builder.Append(encoded[index]);
        }
        FlushBytes();
        decoded = builder.ToString();
        return true;

        void FlushBytes()
        {
            if (bytes.Count == 0)
                return;
            builder.Append(Encoding.UTF8.GetString([.. bytes]));
            bytes.Clear();
        }
    }
}
