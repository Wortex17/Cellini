using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Cellini.Core.Text;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// The canonical location identity of a cnode or an fnode, eg. <c>node:///C:/Music/Album:music:/track1</c>.
/// Used to request nodes and to navigate statically.
/// </summary>
/// <remarks>
/// Immutable. Compares ordinally. A path is a list of <see cref="Steps"/>, the first being the root step with an empty name.
/// A step may switch the facet context with <c>:facet:</c> at the end of its segment. Every following step keeps that context.
/// The root starts in the default context of the scheme, ie. <see cref="NodeContext"/> for <c>node://</c>, the scheme's own Facet for sugar schemes.
/// A step in the <see cref="NodeContext"/> addresses a cnode, a step in any other context the fnode of that context on the cnode of the step.
/// Switches that repeat the inherited context are dropped, so equal locations have equal paths.
/// A Facet needs two <c>:</c>, so a single trailing <c>:</c> belongs to the name, eg. drive <c>C:</c>.
/// Names percent-encode <c>%</c>, <c>/</c>, <c>?</c>, <c>#</c>, control characters, and a trailing <c>:</c> where it would be read as a Facet.
/// See design/NodeGraph.md, "Facet context".
/// </remarks>
public sealed class NodePath : IEquatable<NodePath>
{
    public const string NodeScheme = "node";

    /// <summary>
    /// The reserved facet context in which steps address cnodes, written <c>:node:</c> or <c>::</c>.
    /// </summary>
    public const string NodeContext = "node";

    /// <returns>The root cnode, <c>node:///</c>.</returns>
    public static NodePath Root { get; } = new(NodeScheme, "", [new NodePathStep("")]);

    /// <returns>The scheme in lower case, <see cref="NodeScheme"/> for canonical paths, eg. <c>music</c> for sugar.</returns>
    public string Scheme { get; }

    /// <returns>The authority, empty for local paths, eg. a host for network shares.</returns>
    public string Authority { get; }

    /// <returns>The canonical steps, starting with the root step.</returns>
    public ImmutableArray<NodePathStep> Steps { get; }

    /// <returns>The context the root starts in, and that <c>:.:</c> switches back to. The scheme itself.</returns>
    public string DefaultContext => Scheme;

    /// <returns>Whether the path only has the root step, ie. addresses the root cnode or one of its fnodes.</returns>
    public bool IsRoot => Steps.Length == 1;

    /// <returns>The facet context of the last step.</returns>
    public string Context => GetContext(Steps.Length - 1);

    /// <returns>Whether the path addresses a cnode, ie. its last step is in the <see cref="NodeContext"/>.</returns>
    public bool IsCnodePath => Context == NodeContext;

    /// <returns>The Facet of the addressed fnode, or <c>null</c> if the path addresses a cnode.</returns>
    public string? Facet => IsCnodePath ? null : Context;

    /// <returns>The name of the last step, empty for the root.</returns>
    public string Name => Steps[^1].Name;

    /// <exception cref="ArgumentException">When <paramref name="scheme"/> is not a valid facet identifier starting with a letter.</exception>
    /// <exception cref="ArgumentException">When <paramref name="authority"/> contains <c>/</c>, <c>%</c>, <c>?</c> or <c>#</c>.</exception>
    /// <exception cref="ArgumentException">When <paramref name="steps"/> is empty, the first step has a name, another step has none or is <c>.</c> or <c>..</c>, or a facet switch is no valid facet identifier.</exception>
    public NodePath(string scheme, string authority, ImmutableArray<NodePathStep> steps)
    {
        scheme = scheme.ToLowerInvariant();
        if (!IsValidScheme(scheme))
            throw new ArgumentException($"'{scheme}' is not a valid scheme. Schemes start with a letter and are valid facet identifiers, ie. use only [a-z0-9._-].", nameof(scheme));
        if (authority.AsSpan().IndexOfAny(InvalidAuthorityCharacters) >= 0)
            throw new ArgumentException($"The authority '{authority}' must not contain any of '{InvalidAuthorityCharacters}'.", nameof(authority));
        if (steps.IsDefaultOrEmpty)
            throw new ArgumentException("A path needs at least the root step. Pass [new NodePathStep(\"\")] for the root.", nameof(steps));
        if (steps[0].Name.Length > 0)
            throw new ArgumentException($"The first step is the root step and must have an empty name, not '{steps[0].Name}'.", nameof(steps));

        var builder = ImmutableArray.CreateBuilder<NodePathStep>(steps.Length);
        var context = scheme;
        for (var index = 0; index < steps.Length; index++)
        {
            var step = steps[index];
            if (index > 0 && !IsValidName(step.Name))
                throw new ArgumentException($"'{step.Name}' at step {index} is not a valid name. Names must not be empty, '.' or '..'.", nameof(steps));
            if (step.FacetSwitch is not null && !IsValidFacetId(step.FacetSwitch))
                throw new ArgumentException($"'{step.FacetSwitch}' at step {index} is not a valid facet identifier. Use only [a-z0-9._-]; shorthands like '' and '.' are resolved by {nameof(SwitchContext)}.", nameof(steps));

            // Drop switches that repeat the inherited context, so equal locations have equal paths
            var facetSwitch = step.FacetSwitch == context ? null : step.FacetSwitch;
            context = facetSwitch ?? context;
            builder.Add(new NodePathStep(step.Name, facetSwitch));
        }

        Scheme = scheme;
        Authority = authority;
        Steps = builder.MoveToImmutable();
    }

    /// <returns>Whether <paramref name="facetId"/> is a valid facet identifier, ie. only <c>[a-z0-9._-]</c>, and not <c>.</c>.</returns>
    public static bool IsValidFacetId(string facetId)
    {
        if (facetId.Length == 0 || facetId == ".")
            return false;
        foreach (var character in facetId)
        {
            if (!char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character) && character is not ('.' or '_' or '-'))
                return false;
        }
        return true;
    }

    /// <returns>The facet context of the step at <paramref name="stepIndex"/>.</returns>
    public string GetContext(int stepIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stepIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(stepIndex, Steps.Length);
        for (var index = stepIndex; index >= 0; index--)
        {
            if (Steps[index].FacetSwitch is { } facetSwitch)
                return facetSwitch;
        }
        return DefaultContext;
    }

    /// <returns>A new path with a step appended, eg. <c>track1</c> or, with <paramref name="facetSwitch"/>, <c>track1:lyrics:</c>.</returns>
    /// <param name="facetSwitch">A facet identifier or one of the shorthands <c>""</c> (<c>::</c>) and <c>"."</c> (<c>:.:</c>). <c>null</c> keeps the context.</param>
    /// <exception cref="ArgumentException">When <paramref name="name"/> is empty, <c>.</c> or <c>..</c>, or <paramref name="facetSwitch"/> is invalid.</exception>
    public NodePath Append(string name, string? facetSwitch = null)
    {
        return new NodePath(Scheme, Authority, Steps.Add(new NodePathStep(name, ResolveShorthand(facetSwitch))));
    }

    /// <summary>
    /// <c>..</c>: removes the last step including its facet switch. The context of the remaining path applies.
    /// </summary>
    /// <remarks>
    /// Never goes from an fnode to its cnode, as an fnode is no child of its cnode. Use <see cref="ToCnodePath"/> for that.
    /// </remarks>
    /// <returns>The shorter path, or <c>null</c> for a path with only the root step.</returns>
    public NodePath? Up() => IsRoot ? null : new NodePath(Scheme, Authority, Steps.RemoveAt(Steps.Length - 1));

    /// <summary>
    /// Replaces the facet switch of the last step, ie. <c>:facet:</c>, <c>::</c> or <c>:.:</c> applied to this path.
    /// </summary>
    /// <param name="facetSwitch">A facet identifier or one of the shorthands <c>""</c> (<c>::</c>) and <c>"."</c> (<c>:.:</c>).</param>
    /// <exception cref="ArgumentException">When <paramref name="facetSwitch"/> is invalid.</exception>
    public NodePath SwitchContext(string facetSwitch)
    {
        return new NodePath(Scheme, Authority, Steps.SetItem(Steps.Length - 1, Steps[^1] with { FacetSwitch = ResolveShorthand(facetSwitch) }));
    }

    /// <returns>The path of the first <paramref name="stepCount"/> steps, including their facet switches, or this path itself if it has exactly as many.</returns>
    /// <exception cref="ArgumentOutOfRangeException">When <paramref name="stepCount"/> is below 1, as every path has the root step, or exceeds <see cref="Steps"/>.</exception>
    public NodePath GetSelfOrPrefix(int stepCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(stepCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stepCount, Steps.Length);
        return stepCount == Steps.Length ? this : new NodePath(Scheme, Authority, Steps[..stepCount]);
    }

    /// <summary>
    /// Replaces <paramref name="oldPrefix"/> at the start of this path with <paramref name="newPrefix"/>, eg. to follow a renamed cnode.
    /// The facet switch of this path at the last step of the prefix is kept, so fnodes and private trees move along.
    /// </summary>
    /// <remarks>
    /// Eg. <c>folder/album:music:/track1</c> with <c>folder/album</c> replaced by <c>folder/album2</c> is <c>folder/album2:music:/track1</c>.
    /// </remarks>
    /// <returns>The moved path, or <c>null</c> if this path does not start with <paramref name="oldPrefix"/>.</returns>
    public NodePath? ReplacePrefix(NodePath oldPrefix, NodePath newPrefix)
    {
        if (!StartsWith(oldPrefix))
            return null;
        var boundary = oldPrefix.Steps.Length - 1;
        var steps = newPrefix.Steps.SetItem(newPrefix.Steps.Length - 1, newPrefix.Steps[^1] with { FacetSwitch = Steps[boundary].FacetSwitch ?? (GetContext(boundary) == newPrefix.Context ? null : GetContext(boundary)) });
        return new NodePath(newPrefix.Scheme, newPrefix.Authority, steps.AddRange(Steps[(boundary + 1)..]));
    }

    /// <returns>
    /// Whether this path is <paramref name="prefix"/> or lies below it, including fnodes and private trees of its last step,
    /// eg. <c>folder/album:music:/track1</c> starts with <c>folder/album</c>.
    /// </returns>
    public bool StartsWith(NodePath prefix)
    {
        if (Scheme != prefix.Scheme || Authority != prefix.Authority || Steps.Length < prefix.Steps.Length)
            return false;
        var last = prefix.Steps.Length - 1;
        for (var index = 0; index < last; index++)
        {
            if (Steps[index] != prefix.Steps[index])
                return false;
        }
        // The last step of the prefix only has to match by name and context, this path may switch the context there
        return Steps[last].Name == prefix.Steps[last].Name && (GetContext(last) == prefix.Context || prefix.Context == NodeContext);
    }

    /// <returns><c>::</c>: the cnode of the last step, ie. the subject of an fnode, or this path for a cnode.</returns>
    public NodePath ToCnodePath() => IsCnodePath ? this : SwitchContext(NodeContext);

    /// <exception cref="FormatException">When <paramref name="text"/> is not a valid path. The message names the problem.</exception>
    public static NodePath Parse(string text)
    {
        return TryParse(text, out var path, out var error) ? path : throw new FormatException(error);
    }

    public static bool TryParse(string text, [NotNullWhen(true)] out NodePath? path) => TryParse(text, out path, out _);

    /// <summary>
    /// Parses the written form, eg. <c>node:///C:/Music/Album:music:/track1</c>.
    /// Resolves <c>::</c>, <c>:.:</c>, <c>.</c> and <c>..</c>, and drops a trailing <c>/</c>.
    /// </summary>
    public static bool TryParse(string text, [NotNullWhen(true)] out NodePath? path, [NotNullWhen(false)] out string? error)
    {
        path = null;
        var schemeSeparatorIndex = text.IndexOf("://", StringComparison.Ordinal);
        if (schemeSeparatorIndex <= 0)
        {
            error = $"'{text}' has no scheme, expected eg. 'node:///...'.";
            return false;
        }
        var scheme = text[..schemeSeparatorIndex].ToLowerInvariant();
        if (!IsValidScheme(scheme))
        {
            error = $"'{scheme}' in '{text}' is not a valid scheme.";
            return false;
        }
        if (text.IndexOfAny(['?', '#']) >= 0)
        {
            error = $"'{text}' contains a query or fragment, which node paths do not support. Encode '?' and '#' in names as %3F and %23.";
            return false;
        }

        var remainder = text[(schemeSeparatorIndex + 3)..];
        var pathStartIndex = remainder.IndexOf('/');
        var authority = pathStartIndex < 0 ? remainder : remainder[..pathStartIndex];
        if (authority.AsSpan().IndexOfAny(InvalidAuthorityCharacters) >= 0)
        {
            error = $"'{authority}' in '{text}' is not a valid authority.";
            return false;
        }

        var pathText = pathStartIndex < 0 ? "" : remainder[(pathStartIndex + 1)..];
        // Drop a trailing slash, eg. 'node:///C:/dir/'
        if (pathText.EndsWith('/'))
            pathText = pathText[..^1];

        var steps = new List<NodePathStep> { new("") };
        if (pathText.Length > 0)
        {
            var segments = pathText.Split('/');
            for (var index = 0; index < segments.Length; index++)
            {
                var segment = segments[index];
                if (segment is ".")
                    continue;
                if (segment is "..")
                {
                    // Like RFC 3986, '..' never goes above the root
                    if (steps.Count > 1)
                        steps.RemoveAt(steps.Count - 1);
                    continue;
                }
                if (!TryParseSegment(segment, scheme, out var name, out var facetSwitch, out var segmentError))
                {
                    error = $"'{segment}' in '{text}' is not a valid segment: {segmentError}";
                    return false;
                }

                // The root is a step with an empty name, so it may carry a Facet, eg. 'node:///:music:'
                if (name.Length == 0 && index == 0 && steps.Count == 1)
                {
                    steps[0] = new NodePathStep("", facetSwitch);
                    continue;
                }
                if (!IsValidName(name))
                {
                    error = $"'{segment}' in '{text}' has no valid name. Only the root step, right after '{scheme}://{authority}/', may have an empty name.";
                    return false;
                }
                steps.Add(new NodePathStep(name, facetSwitch));
            }
        }

        path = new NodePath(scheme, authority, [.. steps]);
        error = null;
        return true;
    }

    public bool Equals(NodePath? other)
    {
        return other is not null && Scheme == other.Scheme && Authority == other.Authority && Steps.SequenceEqual(other.Steps);
    }

    public override bool Equals(object? obj) => obj is NodePath other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Scheme);
        hash.Add(Authority);
        foreach (var step in Steps)
            hash.Add(step);
        return hash.ToHashCode();
    }

    public static bool operator ==(NodePath? left, NodePath? right) => left?.Equals(right) ?? right is null;

    public static bool operator !=(NodePath? left, NodePath? right) => !(left == right);

    /// <returns>The canonical written form, eg. <c>node:///folder/album:music:/track1::</c>. Switches to the <see cref="NodeContext"/> are written as <c>::</c>.</returns>
    public override string ToString() => Format(fullyResolved: false);

    /// <returns>The form with the context of every step written out, eg. <c>node:///folder:node:/album:music:/track1:node:</c>. Useful for debugging.</returns>
    public string ToFullyResolvedString() => Format(fullyResolved: true);

    private static bool IsValidScheme(string scheme) => IsValidFacetId(scheme) && char.IsAsciiLetterLower(scheme[0]);

    private static bool IsValidName(string name) => name.Length > 0 && name is not ("." or "..");

    private string? ResolveShorthand(string? facetSwitch) => facetSwitch switch
    {
        "" => NodeContext,
        "." => DefaultContext,
        _ => facetSwitch,
    };

    /// <summary>
    /// Splits a segment into its decoded name and its facet switch.
    /// The facet identifier is the text between the last two <c>:</c>, and only if the segment ends with <c>:</c>.
    /// </summary>
    private static bool TryParseSegment(string segment, string scheme, out string name, out string? facetSwitch, [NotNullWhen(false)] out string? error)
    {
        name = "";
        facetSwitch = null;
        var encodedName = segment;
        // A Facet needs two ':', so a single trailing ':' is part of the name, eg. drive 'C:'
        var separatorIndex = segment.Length >= 2 && segment.EndsWith(':') ? segment.LastIndexOf(':', segment.Length - 2) : -1;
        if (separatorIndex >= 0)
        {
            var facetId = segment[(separatorIndex + 1)..^1];
            facetSwitch = facetId switch
            {
                "" => NodeContext,
                "." => scheme,
                _ => facetId,
            };
            if (!IsValidFacetId(facetSwitch))
            {
                error = $"'{facetId}' is not a valid facet identifier. Use only [a-z0-9._-].";
                return false;
            }

            encodedName = segment[..separatorIndex];
            if (encodedName.EndsWith(':'))
            {
                error = "a name ending with ':' before a Facet has to encode that ':' as %3A, a segment carries at most one Facet.";
                return false;
            }
        }

        if (!PercentEncoding.TryDecode(encodedName, out name))
        {
            error = "it contains an invalid percent escape.";
            return false;
        }
        error = null;
        return true;
    }

    private string Format(bool fullyResolved)
    {
        var builder = new StringBuilder();
        builder.Append(Scheme).Append("://").Append(Authority).Append('/');
        var context = DefaultContext;
        for (var index = 0; index < Steps.Length; index++)
        {
            var step = Steps[index];
            context = step.FacetSwitch ?? context;
            if (index == 0)
            {
                // The root only shows its switch, eg. 'node:///:music:'
                if (step.FacetSwitch is not null)
                    AppendSwitch(builder, step.FacetSwitch, fullyResolved);
                continue;
            }

            if (index > 1 || Steps[0].FacetSwitch is not null)
                builder.Append('/');
            var writtenSwitch = fullyResolved ? context : step.FacetSwitch;
            PercentEncoding.AppendEncoded(builder, step.Name, encodeTrailingColon: MustEncodeTrailingColon(step.Name, writtenSwitch is not null));
            if (writtenSwitch is not null)
                AppendSwitch(builder, writtenSwitch, fullyResolved);
        }
        return builder.ToString();
    }

    /// <summary>
    /// A trailing <c>:</c> is only encoded where it would be read as a Facet:
    /// when the name has another <c>:</c>, eg. <c>a:b%3A</c>, or the step carries a Facet, eg. <c>C%3A:fs:</c>.
    /// </summary>
    private static bool MustEncodeTrailingColon(string name, bool hasSwitch)
    {
        return name.EndsWith(':') && (hasSwitch || name.IndexOf(':') < name.Length - 1);
    }

    private static void AppendSwitch(StringBuilder builder, string facetSwitch, bool fullyResolved)
    {
        builder.Append(':');
        if (fullyResolved || facetSwitch != NodeContext)
            builder.Append(facetSwitch);
        builder.Append(':');
    }

    // A const, as static fields initialize after Root, which already needs it
    private const string InvalidAuthorityCharacters = "/%?#";
}
