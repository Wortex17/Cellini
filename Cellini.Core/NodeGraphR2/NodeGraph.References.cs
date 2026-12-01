using System.Collections.Immutable;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.NodeGraphR2;

// Node references: the index by target, retention of active targets, renames and the source walk, see design/NodeGraph.md, "Node references"
public sealed partial class NodeGraph
{
    public IReadOnlyList<NodePath> GetSources(INode node)
    {
        // Bounded, as every step goes up or to a sibling fnode of another Facet, never back
        for (var step = 0; step < MaxSourceWalkSteps; step++)
        {
            switch (node)
            {
                case IFNode fnode:
                    var sources = fnode.References.Where(reference => reference.Role == NodeReferenceRole.Source).Select(reference => reference.Target).ToList();
                    if (sources.Count > 0)
                        return sources;
                    var subject = fnode.Subject;
                    if (subject.Parent is not IFNode treeFnode)
                        return [subject.Path]; // The subject is canonical, so it is the source itself
                    // The subject lies in the private tree of treeFnode's Facet. Its fnode of that Facet knows more, else go up the tree
                    node = fnode.Facet != treeFnode.Facet && subject.GetFNode(treeFnode.Facet) is { } treeFacetFnode ? treeFacetFnode : treeFnode;
                    break;
                case ICNode cnode:
                    if (cnode.Parent is not IFNode parentFnode)
                        return [cnode.Path];
                    node = cnode.GetFNode(parentFnode.Facet) ?? (INode)parentFnode;
                    break;
                default:
                    return [];
            }
        }
        _logger.LogWarning("The source walk from {Path} did not end after {StepCount} steps", node.Path, MaxSourceWalkSteps);
        return [];
    }

    public Task<IReadOnlyList<IFNode>> FindReferencingAsync(NodePath target)
    {
        ThrowIfNoNodePath(target);
        return RunUpdateAsync<IReadOnlyList<IFNode>>(() => _referencesByTarget.TryGetValue(target, out var holders) ? [.. holders] : []);
    }

    /// <remarks>Runs in the update loop.</remarks>
    private void IndexReferences(FNode fnode)
    {
        foreach (var reference in fnode.References)
        {
            if (!_referencesByTarget.TryGetValue(reference.Target, out var holders))
                _referencesByTarget[reference.Target] = holders = [];
            holders.Add(fnode);
        }
    }

    /// <remarks>Runs in the update loop.</remarks>
    private void UnindexReferences(FNode fnode)
    {
        foreach (var reference in fnode.References)
        {
            if (_referencesByTarget.TryGetValue(reference.Target, out var holders) && holders.Remove(fnode) && holders.Count == 0)
                _referencesByTarget.Remove(reference.Target);
        }
    }

    /// <summary>
    /// Replaces the references of <paramref name="fnode"/>, keeping the index up to date.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    private void ReplaceReferences(FNode fnode, ImmutableArray<NodeReference> references)
    {
        if (fnode.References.SequenceEqual(references))
            return;
        UnindexReferences(fnode);
        fnode.SetReferences(references);
        IndexReferences(fnode);
        MarkChanged(fnode, NodeChangeKinds.References);
    }

    /// <summary>
    /// Renames the references to <paramref name="oldPath"/> and everything below it, after a rename.
    /// </summary>
    /// <remarks>Runs in the update loop. Only references of known fnodes are renamed, as only those are indexed.</remarks>
    private void RenameReferenceTargets(NodePath oldPath, NodePath newPath)
    {
        var holders = _referencesByTarget.Where(entry => entry.Key.StartsWith(oldPath)).SelectMany(entry => entry.Value).Distinct().ToList();
        foreach (var holder in holders)
        {
            var renamed = holder.References.Select(reference => reference.Target.ReplacePrefix(oldPath, newPath) is { } target ? reference with { Target = target } : reference).ToImmutableArray();
            ReplaceReferences(holder, renamed);
            _logger.LogTrace("Renamed the references of {Path} from {OldPath} to {NewPath}", holder.Path, oldPath, newPath);
        }
    }

    /// <summary>
    /// Retains the target cnodes of all active references, as with filter "none", with their parent chains.
    /// </summary>
    /// <remarks>Runs in the update loop. Targets that are not known are not retained, like the node of a pin.</remarks>
    private void RetainReferenceTargets(HashSet<Node> retained)
    {
        foreach (var (target, holders) in _referencesByTarget)
        {
            var isActive = holders.Any(holder => !holder.IsDetached && holder.References.Any(reference => reference.IsActive && reference.Target == target));
            if (isActive && _nodesByPath.TryGetValue(target.ToCnodePath(), out var targetNode))
                RetainWithChain(retained, targetNode);
        }
    }

    /// <returns>The known target cnodes of the active references of <paramref name="fnode"/>, for the cleanup to check once it is gone.</returns>
    private IEnumerable<Node> GetActiveTargetNodes(FNode fnode)
    {
        foreach (var reference in fnode.References)
        {
            if (reference.IsActive && _nodesByPath.TryGetValue(reference.Target.ToCnodePath(), out var target))
                yield return target;
        }
    }

    private const int MaxSourceWalkSteps = 1000;
}
