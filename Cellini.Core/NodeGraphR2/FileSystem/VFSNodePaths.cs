using System.Diagnostics.CodeAnalysis;
using Cellini.Core.VFS;

namespace Cellini.Core.NodeGraphR2.FileSystem;

/// <summary>
/// Maps the node paths of canonical cnodes to VFS paths and back, segment by segment. Only the encoding differs.
/// </summary>
/// <remarks>
/// The authority is carried over, eg. <c>node://server/share/dir</c> is <c>vfs://server/share/dir</c>.
/// Anything below a Facet has no VFS path, eg. the private tree of an archive. Its file is found via its source instead.
/// See design/VFS.md, "Node paths".
/// </remarks>
public static class VFSNodePaths
{
    /// <returns>Whether <paramref name="cnodePath"/> is a canonical <c>node://</c> cnode path, ie. every step in the node context without a Facet on the way.</returns>
    public static bool TryToVFSPath(NodePath cnodePath, [NotNullWhen(true)] out VFSPath? vfsPath)
    {
        vfsPath = null;
        if (cnodePath.Scheme != NodePath.NodeScheme)
            return false;
        foreach (var step in cnodePath.Steps)
        {
            if (step.FacetSwitch is not null)
                return false;
        }
        vfsPath = new VFSPath(cnodePath.Authority, [.. cnodePath.Steps.Skip(1).Select(step => step.Name)]);
        return true;
    }

    /// <summary>
    /// Reads an address a user typed or pasted: a <c>node://</c> path, a <c>vfs://</c> path or an absolute native path, eg. <c>C:\Users</c>.
    /// </summary>
    /// <remarks>Keeps the casing as typed. Pass the result through a <see cref="INodePathCasingResolver"/> before navigating.</remarks>
    /// <param name="error">Why <paramref name="text"/> is no address, for users</param>
    public static bool TryParseAddress(string text, [NotNullWhen(true)] out NodePath? path, [NotNullWhen(false)] out string? error)
    {
        error = null;
        if (NodePath.TryParse(text, out path) && path.Scheme == NodePath.NodeScheme)
            return true;
        if (VFSPath.TryParse(text, out var vfsPath) || VFSPath.TryFromNativePath(text, out vfsPath))
        {
            path = ToNodePath(vfsPath);
            return true;
        }
        path = null;
        error = $"'{text}' is neither a {NodePath.NodeScheme}:// or {VFSPath.Scheme}:// path nor an absolute native path.";
        return false;
    }

    /// <returns>The canonical cnode path of <paramref name="vfsPath"/>, eg. <c>node:///C:/dir</c> for <c>vfs:///C:/dir</c>.</returns>
    public static NodePath ToNodePath(VFSPath vfsPath)
    {
        return new NodePath(NodePath.NodeScheme, vfsPath.Authority, [new NodePathStep(""), .. vfsPath.Segments.Select(name => new NodePathStep(name))]);
    }
}
