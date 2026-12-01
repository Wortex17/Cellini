using System.Collections.Immutable;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.NodeGraphR2.FileSystem;

/// <summary>
/// Looks up the actual casing of canonical node paths through the VFS, segment by segment.
/// </summary>
/// <remarks>
/// Covers the steps that map to VFS paths, ie. up to and including the first step with a facet switch. Steps after it are kept as they are.
/// Stops at the first step that does not exist or cannot be read.
/// </remarks>
public sealed class VFSNodePathCasingResolver(IVirtualFileSystem vfs, ILogger<VFSNodePathCasingResolver> logger) : INodePathCasingResolver
{
    public async Task<NodePath> ResolveCasingAsync(NodePath path, CancellationToken cancellationToken = default)
    {
        if (path.Scheme != NodePath.NodeScheme)
            return path;

        using var reader = vfs.CreateReader(new VFSReason("casing", path.ToString()));
        var steps = path.Steps.ToBuilder();
        var names = ImmutableArray.CreateBuilder<string>();
        for (var index = 1; index < steps.Count; index++)
        {
            var step = steps[index];
            VFSEntry? entry;
            try
            {
                entry = await reader.GetEntryAsync(new VFSPath(path.Authority, [.. names, step.Name]), cancellationToken: cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                logger.LogDebug(exception, "Cannot look up the casing of {Name} in {Path}, keeping the rest as it is", step.Name, path);
                break;
            }
            if (entry is null)
                break;

            steps[index] = step with { Name = entry.Name };
            names.Add(entry.Name);
            // Below a Facet there are no VFS paths
            if (step.FacetSwitch is not null)
                break;
        }

        var resolved = new NodePath(path.Scheme, path.Authority, steps.ToImmutable());
        if (resolved != path)
            logger.LogDebug("Resolved the casing of {Path} to {ResolvedPath}", path, resolved);
        return resolved;
    }
}
