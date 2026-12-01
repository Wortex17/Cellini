using Cellini.Core.VFS;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.NodeGraphR2;

// Changesets and rematerializing, see design/NodeGraph.md, "Reactive graph"
public sealed partial class NodeGraph
{
    public event EventHandler<NodeChangesetEventArgs>? ChangesetApplied;

    public async Task ApplyChangesetAsync(NodeChangeset changeset)
    {
        if (changeset.IsEmpty)
            return;

        // One changeset after another, as adds and dirtied paths wait for providers between their updates
        await _changesetLock.WaitAsync();
        try
        {
            _logger.LogDebug("Applying changeset: {Changeset}", changeset);
            var additions = await RunUpdateAsync(() => ApplyDeletesAndPlanAdds(changeset));

            using var vfsProbe = _vfs.CreateCachingReader(new VFSReason("changeset", changeset.ToString()));
            var attemptedAdditions = new List<(PlannedAddition Addition, IReadOnlyList<(string Facet, MaterializationAttemptResult Result)> Attempts)>();
            foreach (var addition in additions)
                attemptedAdditions.Add((addition, await AttemptAllAsync(addition.CnodePath, addition.Facets, vfsProbe, CancellationToken.None)));

            await RunUpdateAsync(() => ApplyAddsAndRenames(changeset, attemptedAdditions));

            foreach (var path in SortParentsFirst(changeset.Dirtied))
                await RefreshAsync(path);

            await RunUpdateAsync(() =>
            {
                RaiseChangesetApplied(changeset);
                return true;
            });
        }
        finally
        {
            _changesetLock.Release();
        }
    }

    public async Task RematerializeAsync(NodePath path, CancellationToken cancellationToken = default)
    {
        ThrowIfNoNodePath(path);
        var cnodePath = path.ToCnodePath();
        var facets = await RunUpdateAsync(() => GetFacetsToRematerialize(path));
        if (facets is null)
            return; // Unknown

        using var vfsProbe = _vfs.CreateCachingReader(new VFSReason("rematerialize", path.ToString()));
        var attempts = await AttemptAllAsync(cnodePath, facets, vfsProbe, cancellationToken);
        await RunUpdateAsync(() => ApplyRematerialization(cnodePath, attempts));
    }

    public async Task RefreshAsync(NodePath path, CancellationToken cancellationToken = default)
    {
        await RematerializeAsync(path, cancellationToken);
        // The children of a node count as part of its data, so an expanded node lists them again
        await RunUpdateAsync(() => RelistIfExpanded(path));
    }

    /// <summary>
    /// Subscribes to the providers that report changes.
    /// </summary>
    private void SubscribeToReporters()
    {
        var providers = new HashSet<object> { _canonicalProvider };
        foreach (var facet in _providerLocator.Facets)
            providers.Add(_providerLocator.GetProvider(facet)!);
        foreach (var provider in providers)
        {
            if (provider is INodeChangeReporter reporter)
            {
                reporter.ChangesetReported += HandleChangesetReported;
                _reporters.Add(reporter);
            }
        }
    }

    private void UnsubscribeFromReporters()
    {
        foreach (var reporter in _reporters)
            reporter.ChangesetReported -= HandleChangesetReported;
        _reporters.Clear();
    }

    private void HandleChangesetReported(object? sender, NodeChangeset changeset)
    {
        if (_isDisposed != 0)
            return;
        ApplyChangesetAsync(changeset).ContinueWith(
            task => _logger.LogError(task.Exception, "Applying a changeset of {Reporter} failed", sender?.GetType().Name),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>
    /// Sorts paths into their hierarchy, parents before children.
    /// </summary>
    private static IEnumerable<NodePath> SortParentsFirst(IEnumerable<NodePath> paths)
    {
        return paths.Distinct().OrderBy(path => path.Steps.Length).ThenBy(path => path.ToString(), StringComparer.Ordinal);
    }

    /// <summary>
    /// Applies the deletes, marks listings the changeset overtook, and plans the adds that would be retained.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    private List<PlannedAddition> ApplyDeletesAndPlanAdds(NodeChangeset changeset)
    {
        var area = new List<Node>();
        foreach (var path in SortParentsFirst(changeset.Deleted))
        {
            MarkOvertaken(path);
            if (TryGetNode(path) is Node node && !node.IsDetached)
                area.AddRange(Delete(node));
        }
        CleanUp([.. area, .. UpdateExpansions()]);

        var additions = new List<PlannedAddition>();
        foreach (var path in SortParentsFirst(changeset.Added))
        {
            MarkOvertaken(path);
            var cnodePath = path.ToCnodePath();
            var retainedFacets = GetRetainingFacets(cnodePath);
            // An added fnode path is only materialized if its own Facet would be retained
            var facets = path.Facet is { } facet
                ? retainedFacets.Contains(facet) || _pinsByPath.ContainsKey(path) ? [facet] : []
                : retainedFacets.SelectFrom(_providerLocator.Facets).ToList();
            if (facets.Count == 0)
                continue; // Would not be retained, so it is ignored
            additions.Add(new PlannedAddition(cnodePath, facets));
        }
        return additions;
    }

    /// <summary>
    /// Applies the attempted adds and the renames.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    private bool ApplyAddsAndRenames(NodeChangeset changeset, List<(PlannedAddition Addition, IReadOnlyList<(string Facet, MaterializationAttemptResult Result)> Attempts)> attemptedAdditions)
    {
        var area = new List<Node>();
        foreach (var (addition, attempts) in attemptedAdditions)
        {
            var successes = attempts.Where(attempt => attempt.Result.Data is not null).ToList();
            if (successes.Count == 0)
                continue;
            if (EnsureCnode(addition.CnodePath) is not { } cnode)
            {
                foreach (var success in successes)
                    success.Result.Data!.Dispose();
                continue;
            }
            foreach (var (facet, result) in successes)
            {
                if (cnode.GetFNode(facet) is null)
                    AddFNode(cnode, facet, result.Data!, result.Error, result.References);
                else
                    result.Data!.Dispose(); // Known already, rematerializing refreshes it
            }
            AddToExpansionOfParent(cnode);
            area.Add(cnode);
        }

        foreach (var rename in changeset.Renamed.OrderBy(rename => rename.OldPath.Steps.Length).ThenBy(rename => rename.OldPath.ToString(), StringComparer.Ordinal))
            area.AddRange(ApplyRename(rename));

        CleanUp([.. area, .. UpdateExpansions()]);
        return true;
    }

    /// <summary>
    /// Moves a node with everything below it to its new path. Treated as a delete if the new parent is unknown or the node would not be retained there.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    /// <returns>Nodes for the cleanup to check.</returns>
    private List<Node> ApplyRename(NodeRename rename)
    {
        // A node moves with its cnode, so renames of fnode paths move their subject
        var oldPath = rename.OldPath.ToCnodePath();
        var newPath = rename.NewPath.ToCnodePath();
        MarkOvertaken(oldPath);
        MarkOvertaken(newPath);
        if (oldPath == newPath || TryGetNode(oldPath) is not CNode cnode || cnode.Parent is null)
            return [];

        var area = new List<Node>();
        if (TryGetNode(newPath) is Node target)
        {
            _logger.LogError("Renaming {OldPath} to {NewPath} is invalid, as {NewPath} is known. It is deleted first", oldPath, newPath, newPath);
            area.AddRange(Delete(target));
        }

        var newParentPath = newPath.Up()!;
        INode? newParent = newParentPath.IsCnodePath ? TryGetNode(newParentPath) as CNode : TryGetNode(newParentPath) as FNode;
        if (newParent is null)
        {
            _logger.LogDebug("Renamed {OldPath} to {NewPath}, whose parent is unknown, so it is deleted", oldPath, newPath);
            area.AddRange(Delete(cnode));
            return area;
        }

        // Unhook from the old parent, hook into the new one
        RemoveFromExpansions(cnode);
        area.AddRange(Unlink(cnode));
        cnode.SetParent(newParent);
        Link(cnode, newParent);

        // Move the whole subtree in the index
        foreach (var node in EnumerateSubtree(cnode))
        {
            var movedPath = node.Path.ReplacePrefix(oldPath, newPath)!;
            _nodesByPath.TryRemove(node.Path, out _);
            node.SetPath(movedPath);
            _nodesByPath[movedPath] = node;
            MarkChanged(node, NodeChangeKinds.Path);
        }
        AddToExpansionOfParent(cnode);
        // References to the moved nodes move with them, so they still retain them at the new path
        RenameReferenceTargets(oldPath, newPath);
        _logger.LogDebug("Renamed {OldPath} to {NewPath}", oldPath, newPath);

        // Expansions of the subtree stay with the pins on the old paths, so they stop before retention is checked
        area.AddRange(UpdateExpansions());
        if (!CollectRetained().Contains(cnode))
        {
            _logger.LogDebug("Renamed {NewPath} is not retained there, so it is deleted", newPath);
            area.AddRange(Delete(cnode));
        }
        return area;
    }

    /// <returns>The node, its fnodes, and everything below both, parents first.</returns>
    private static IEnumerable<Node> EnumerateSubtree(Node node)
    {
        yield return node;
        var children = node switch
        {
            CNode cnode => cnode.FNodes.Cast<Node>().Concat(cnode.Children.Cast<Node>()),
            FNode fnode => fnode.Children.Cast<Node>(),
            _ => [],
        };
        foreach (var child in children.ToList())
        {
            foreach (var descendant in EnumerateSubtree(child))
                yield return descendant;
        }
    }

    /// <summary>
    /// Removes a node with everything below it, even if retained. Pins on them stay and wait.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    /// <returns>The node it hung off and the targets of its active references, for the cleanup to check.</returns>
    private List<Node> Delete(Node node)
    {
        // Children first, so every node is a leaf when it is discarded
        var area = new List<Node>();
        foreach (var descendant in EnumerateSubtree(node).Reverse().ToList())
        {
            if (descendant is CNode descendantCnode)
                RemoveFromExpansions(descendantCnode);
            if (descendant is FNode descendantFnode)
                area.AddRange(GetActiveTargetNodes(descendantFnode));
            Discard(descendant);
        }
        _logger.LogDebug("Deleted {Path}", node.Path);
        switch (node)
        {
            case FNode fnode:
                area.Add((Node)fnode.Subject);
                break;
            case CNode { Parent: Node parent }:
                area.Add(parent);
                break;
        }
        return area;
    }

    /// <summary>
    /// Removes a cnode from the children of its parent.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    /// <returns>The old parent, for the cleanup to check.</returns>
    private List<Node> Unlink(CNode cnode)
    {
        switch (cnode.Parent)
        {
            case CNode parentCnode:
                parentCnode.RemoveChild(cnode);
                MarkChanged(parentCnode, NodeChangeKinds.Children);
                return [parentCnode];
            case FNode parentFnode:
                parentFnode.RemoveChild(cnode);
                MarkChanged(parentFnode, NodeChangeKinds.Children);
                return [parentFnode];
            default:
                return [];
        }
    }

    /// <remarks>Runs in the update loop.</remarks>
    private void Link(CNode cnode, INode parent)
    {
        switch (parent)
        {
            case CNode parentCnode:
                parentCnode.AddChild(cnode);
                MarkChanged(parentCnode, NodeChangeKinds.Children);
                break;
            case FNode parentFnode:
                parentFnode.AddChild(cnode);
                MarkChanged(parentFnode, NodeChangeKinds.Children);
                break;
        }
    }

    /// <summary>
    /// The Facets a cnode at <paramref name="cnodePath"/> would be retained with: those of pins on it, and those of an expansion of its parent.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    private FacetFilter GetRetainingFacets(NodePath cnodePath)
    {
        var facets = FacetFilter.None;
        if (_pinsByPath.TryGetValue(cnodePath, out var pins))
        {
            foreach (var pin in pins)
                facets = facets.Union(pin.Filter);
        }
        if (cnodePath.Up() is { } parentPath && _expansionsByPath.TryGetValue(parentPath, out var expansion) && expansion.ListedQuery is not null)
            facets = facets.Union(expansion.KeptFacets);
        return facets;
    }

    /// <returns>The Facets to attempt again, or <c>null</c> if the node is unknown.</returns>
    /// <remarks>Runs in the update loop.</remarks>
    private List<string>? GetFacetsToRematerialize(NodePath path)
    {
        if (TryGetNode(path) is not { } node)
            return null;
        if (node is IFNode fnode)
            return [fnode.Facet];

        var cnode = (ICNode)node;
        var retainingFacets = GetRetainingFacets(cnode.Path);
        // A node nobody retains, eg. one kept as cache, is refreshed with the Facets it has
        return retainingFacets.IsNone
            ? [.. cnode.FNodes.Select(existing => existing.Facet)]
            : [.. retainingFacets.SelectFrom(_providerLocator.Facets)];
    }

    /// <summary>
    /// Applies the attempts of a rematerialization: replaces or keeps data, adds new fnodes and drops those no longer given.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    private bool ApplyRematerialization(NodePath cnodePath, IReadOnlyList<(string Facet, MaterializationAttemptResult Result)> attempts)
    {
        if (TryGetNode(cnodePath) is not CNode cnode)
        {
            foreach (var (_, result) in attempts)
                result.Data?.Dispose();
            return false;
        }

        var area = new List<Node> { cnode };
        foreach (var (facet, result) in attempts)
        {
            var existing = (FNode?)cnode.GetFNode(facet);
            if (result.IsUnchanged)
                continue;
            if (result.Data is { } data)
            {
                if (existing is null)
                {
                    AddFNode(cnode, facet, data, result.Error, result.References);
                }
                else
                {
                    existing.ReplaceData(data, result.Error);
                    MarkChanged(existing, NodeChangeKinds.Data);
                    area.AddRange(GetActiveTargetNodes(existing)); // In case the new references no longer retain them
                    ReplaceReferences(existing, result.References);
                }
            }
            else if (existing is not null)
            {
                // The provider no longer gives the Facet, or fails to
                area.AddRange(Delete(existing));
            }
        }
        _logger.LogDebug("Rematerialized {Path}", cnodePath);
        CleanUp(area);
        return true;
    }

    /// <summary>
    /// Adds a cnode to the children of the expansion of its parent, so the expansion retains it.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    private void AddToExpansionOfParent(CNode cnode)
    {
        if (cnode.Path.Up() is { } parentPath && _expansionsByPath.TryGetValue(parentPath, out var expansion) && expansion.ListedQuery is not null && expansion.Node == cnode.Parent)
            expansion.Children.Add(cnode);
    }

    /// <remarks>Runs in the update loop.</remarks>
    private void RemoveFromExpansions(CNode cnode)
    {
        if (cnode.Path.Up() is { } parentPath && _expansionsByPath.TryGetValue(parentPath, out var expansion))
            expansion.Children.Remove(cnode);
    }

    /// <summary>
    /// Marks a listing in progress of the parent of <paramref name="path"/> as overtaken, so it runs again once applied.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    private void MarkOvertaken(NodePath path)
    {
        if (path.ToCnodePath().Up() is { } parentPath && _expansionsByPath.TryGetValue(parentPath, out var expansion) && expansion.RunningQuery is not null)
            expansion.IsOvertaken = true;
    }

    /// <remarks>Runs in the update loop. A throwing handler is logged.</remarks>
    private void RaiseChangesetApplied(NodeChangeset changeset)
    {
        try
        {
            ChangesetApplied?.Invoke(this, new NodeChangesetEventArgs(changeset));
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "A handler of an applied changeset failed");
        }
    }

    /// <summary>
    /// An added path that would be retained, with the Facets to attempt on it.
    /// </summary>
    private sealed record PlannedAddition(NodePath CnodePath, IReadOnlyList<string> Facets);
}
