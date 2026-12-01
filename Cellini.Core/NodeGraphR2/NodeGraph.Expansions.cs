using Cellini.Core.VFS;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.NodeGraphR2;

// Expansions: listings of the children of pinned nodes, see design/NodeGraph.md, "Expansion"
public sealed partial class NodeGraph
{
    /// <summary>
    /// Brings the expansions in line with the pins: starts listings for new or changed merged queries once their node exists,
    /// and stops expansions nobody asks for any more.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    /// <returns>The children and fnodes of stopped expansions, to clean up.</returns>
    private List<Node> UpdateExpansions()
    {
        var queriesByPath = new Dictionary<NodePath, ExpansionQuery>();
        foreach (var (path, pins) in _pinsByPath)
        {
            ExpansionQuery? merged = null;
            foreach (var pin in pins)
            {
                if (pin.Expansion is { } expansion)
                    merged = merged is null ? expansion : merged.Merge(expansion);
            }
            if (merged is not null)
                queriesByPath[path] = merged;
        }

        var area = new List<Node>();
        foreach (var expansion in _expansionsByPath.Values.ToList())
        {
            // Stop expansions nobody asks for, and those whose node went, was renamed away or was replaced by a new one
            if (!queriesByPath.ContainsKey(expansion.Path) || _nodesByPath.GetValueOrDefault(expansion.Path) != expansion.Node || expansion.Node.IsDetached)
                StopExpansion(expansion, area);
        }

        foreach (var (path, query) in queriesByPath)
        {
            if (!_nodesByPath.TryGetValue(path, out var node))
                continue; // Waits for its node, like the pin
            if (!_expansionsByPath.TryGetValue(path, out var expansion))
                _expansionsByPath[path] = expansion = new ExpansionState(path, node);

            var isUpToDate = expansion.RunningQuery is null
                ? query.Equals(expansion.ListedQuery) || query.Equals(expansion.FailedQuery)
                : query.Equals(expansion.RunningQuery);
            if (!isUpToDate)
                StartListing(expansion, query);
        }
        return area;
    }

    /// <remarks>Runs in the update loop.</remarks>
    private void StopExpansion(ExpansionState expansion, List<Node> area)
    {
        _expansionsByPath.Remove(expansion.Path);
        CancelListing(expansion);
        expansion.ReplaceHandle(null);
        foreach (var child in expansion.Children)
        {
            area.Add(child);
            area.AddRange(child.FNodes.Cast<Node>());
        }
        if (!expansion.Node.IsDetached)
        {
            expansion.Node.SetChildrenState(ChildrenListingState.NotListed, null);
            MarkChanged(expansion.Node, NodeChangeKinds.State);
        }
        _logger.LogDebug("Stopped expanding {Path}", expansion.Path);
    }

    /// <remarks>Runs in the update loop.</remarks>
    private static void CancelListing(ExpansionState expansion)
    {
        if (expansion.Cancellation is not { } cancellation)
            return;
        expansion.Cancellation = null;
        expansion.RunningQuery = null;
        cancellation.Cancel();
        cancellation.Dispose();
    }

    /// <summary>
    /// Starts listing the children of the node of <paramref name="expansion"/> with <paramref name="query"/>, replacing a listing in progress.
    /// </summary>
    /// <remarks>Runs in the update loop. The listing itself runs outside it.</remarks>
    private void StartListing(ExpansionState expansion, ExpansionQuery query)
    {
        CancelListing(expansion);
        var cancellation = new CancellationTokenSource();
        expansion.Cancellation = cancellation;
        expansion.RunningQuery = query;

        var node = expansion.Node;
        node.SetChildrenState(expansion.ListedQuery is null ? ChildrenListingState.Listing : ChildrenListingState.Relisting, node.ChildrenError);
        MarkChanged(node, NodeChangeKinds.State);
        _logger.LogDebug("Listing {Path} for {Query}", node.Path, query);

        var token = cancellation.Token;
        Task.Run(() => RunListingAsync(expansion, query, token), CancellationToken.None).ContinueWith(
            task => _logger.LogError(task.Exception, "Listing {Path} failed unexpectedly", node.Path),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>
    /// Lists the children, runs the materialization attempts on them for the Facets of the query that came not along, and queues the result.
    /// </summary>
    /// <remarks>Runs outside the update loop.</remarks>
    private async Task RunListingAsync(ExpansionState expansion, ExpansionQuery query, CancellationToken cancellationToken)
    {
        var node = expansion.Node;
        using var vfsProbe = _vfs.CreateCachingReader(new VFSReason("discovery", node.Path.ToString()));
        CNodeList list;
        IReadOnlyCollection<string> immediateFacets;
        try
        {
            (list, immediateFacets) = node switch
            {
                CNode => (await _canonicalProvider.ListAsync(node.Path, query, vfsProbe, cancellationToken), _canonicalProvider.ImmediateFacets),
                FNode fnode => (await ListPrivateAsync(fnode, query, vfsProbe, cancellationToken), [fnode.Facet]),
                _ => throw new InvalidOperationException($"'{node.Path}' is neither a cnode nor an fnode."),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return; // Replaced or no longer needed, which the update loop already knows
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Listing {Path} failed", node.Path);
            await RunUpdateAsync(() => ApplyListingFailure(expansion, query, NodeError.FromException(exception)));
            return;
        }

        var facetsToAttempt = query.Filter.SelectFrom(_providerLocator.Facets).Where(facet => !immediateFacets.Contains(facet)).ToList();
        var children = new List<ListedChild>(list.Entries.Length);
        try
        {
            foreach (var entry in list.Entries)
            {
                if (!TryGetChildPath(node.Path, entry.Name, out var childPath))
                {
                    _logger.LogWarning("Listing {Path} gave the invalid name {Name}, which is skipped", node.Path, entry.Name);
                    DisposeData(entry.ImmediateFacets);
                    continue;
                }
                // A child known from before keeps its fnodes, so only the missing Facets are attempted
                var knownChild = TryGetNode(childPath) as ICNode;
                var facets = facetsToAttempt.Where(facet => knownChild?.GetFNode(facet) is null).ToList();
                children.Add(new ListedChild(childPath, entry, AttemptAllAsync(childPath, facets, vfsProbe, cancellationToken)));
            }
            await Task.WhenAll(children.Select(child => child.Attempts));
        }
        catch
        {
            foreach (var child in children)
                child.DisposeData();
            foreach (var entry in list.Entries.Skip(children.Count))
                DisposeData(entry.ImmediateFacets);
            list.Handle?.Dispose();
            if (cancellationToken.IsCancellationRequested)
                return;
            throw;
        }

        // A private listing delivers the Facet of its fnode with every child, also if the query does not ask for it
        var keptFacets = node is FNode listedFnode ? query.Filter.Union(FacetFilter.Of(listedFnode.Facet)) : query.Filter;
        await RunUpdateAsync(() => ApplyListing(expansion, query, keptFacets, children, list.Handle));
    }

    private async Task<CNodeList> ListPrivateAsync(FNode fnode, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        if (_providerLocator.GetProvider(fnode.Facet) is not { } provider)
            throw new InvalidOperationException($"No provider for the Facet '{fnode.Facet}' lists the private children of '{fnode.Path}'.");
        return await provider.ListPrivateAsync(fnode, query, vfsProbe, cancellationToken);
    }

    /// <returns>Whether <paramref name="name"/> is a valid child name. The child is a cnode, also below an fnode.</returns>
    private static bool TryGetChildPath(NodePath parentPath, string name, out NodePath childPath)
    {
        try
        {
            childPath = parentPath.Append(name, NodePath.NodeContext);
            return true;
        }
        catch (ArgumentException)
        {
            childPath = parentPath;
            return false;
        }
    }

    private static void DisposeData(IEnumerable<ImmediateFacet> facets)
    {
        foreach (var facet in facets)
            facet.Data.Dispose();
    }

    /// <summary>
    /// Applies a listing: creates the children that got a Facet, with their fnodes, and replaces the children of the expansion.
    /// Children of the last listing that were not listed again are left to the cleanup.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    /// <param name="keptFacets">The Facets the children are created and retained with: the filter of the query, and for a private listing the Facet of its fnode.</param>
    /// <param name="handle">The handle of the provider that keeps the listing up to date. Replaces the one of the last listing.</param>
    private bool ApplyListing(ExpansionState expansion, ExpansionQuery query, FacetFilter keptFacets, List<ListedChild> listedChildren, IDisposable? handle)
    {
        var node = expansion.Node;
        if (expansion.RunningQuery != query || !ReferenceEquals(_expansionsByPath.GetValueOrDefault(expansion.Path), expansion) || node.IsDetached)
        {
            // Replaced or stopped meanwhile
            foreach (var child in listedChildren)
                child.DisposeData();
            handle?.Dispose();
            return false;
        }
        expansion.ReplaceHandle(handle);
        expansion.Cancellation?.Dispose();
        expansion.Cancellation = null;
        expansion.RunningQuery = null;

        // The children of the last listing with their fnodes, as a child that is not listed again only becomes virtual without them
        var area = new List<Node>();
        foreach (var oldChild in expansion.Children)
        {
            area.Add(oldChild);
            area.AddRange(oldChild.FNodes.Cast<Node>());
        }
        var children = new HashSet<CNode>();
        foreach (var listedChild in listedChildren)
        {
            var facets = new List<ImmediateFacet>();
            foreach (var immediateFacet in listedChild.Entry.ImmediateFacets)
            {
                if (keptFacets.Contains(immediateFacet.Facet))
                    facets.Add(immediateFacet);
                else
                    immediateFacet.Data.Dispose(); // Providers only deliver Facets in the filter, but in case one does
            }
            foreach (var (facet, result) in listedChild.Attempts.Result)
            {
                if (result.Data is { } data)
                    facets.Add(new ImmediateFacet(facet, data, result.Error, result.References));
            }

            // A child without any Facet is not created, nor kept by the expansion if it is known but virtual
            if (facets.Count == 0 && TryGetNode(listedChild.Path) is not ICNode { IsVirtual: false })
                continue;
            var child = EnsureCnode(listedChild.Path)!;
            foreach (var facet in facets)
            {
                if (child.GetFNode(facet.Facet) is null)
                    AddFNode(child, facet.Facet, facet.Data, facet.Error, facet.References);
                else
                    facet.Data.Dispose(); // The known child keeps its fnode, rematerializing refreshes it
            }
            children.Add(child);
            area.AddRange(child.FNodes.Cast<Node>());
        }

        expansion.Children = children;
        expansion.ListedQuery = query;
        expansion.KeptFacets = keptFacets;
        expansion.FailedQuery = null;

        // Children of the last listing that were not listed again, and fnodes outside the filter, are no longer retained by the expansion
        CleanUp(area);
        // Children may have pins with expansions that waited for them
        CleanUp(UpdateExpansions());

        // Only now, so readers on other threads never see the state before the children are final
        node.SetChildrenState(ChildrenListingState.Listed, null);
        MarkChanged(node, NodeChangeKinds.State);
        _logger.LogDebug("Listed {Count} children of {Path}", children.Count, node.Path);

        // A changeset in its area overtook the listing, so it may miss changes. It runs again, once
        if (expansion.IsOvertaken && !node.IsDetached && ReferenceEquals(_expansionsByPath.GetValueOrDefault(expansion.Path), expansion))
        {
            expansion.IsOvertaken = false;
            _logger.LogDebug("Listing {Path} again, as a changeset overtook it", node.Path);
            StartListing(expansion, query);
        }
        return true;
    }

    /// <summary>
    /// Marks the listing as failed. Children of an earlier listing stay in place, and the same query is not listed again by itself.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    private bool ApplyListingFailure(ExpansionState expansion, ExpansionQuery query, NodeError error)
    {
        if (expansion.RunningQuery != query || !ReferenceEquals(_expansionsByPath.GetValueOrDefault(expansion.Path), expansion))
            return false;
        expansion.IsOvertaken = false;
        expansion.Cancellation?.Dispose();
        expansion.Cancellation = null;
        expansion.RunningQuery = null;
        expansion.FailedQuery = query;
        expansion.Node.SetChildrenState(ChildrenListingState.Failed, error);
        MarkChanged(expansion.Node, NodeChangeKinds.State);
        return true;
    }

    /// <summary>
    /// Retains the children of all expansions, with the fnodes in the filter of their last listing.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    private void RetainExpansionChildren(HashSet<Node> retained)
    {
        foreach (var expansion in _expansionsByPath.Values)
        {
            foreach (var child in expansion.Children)
            {
                if (child.IsDetached)
                    continue;
                RetainWithChain(retained, child);
                foreach (var fnode in child.FNodes)
                {
                    if (expansion.KeptFacets.Contains(fnode.Facet))
                        RetainWithChain(retained, (Node)fnode);
                }
            }
        }
    }

    /// <remarks>Runs in the update loop, as part of disposing.</remarks>
    private void CancelAllListings()
    {
        foreach (var expansion in _expansionsByPath.Values)
        {
            CancelListing(expansion);
            expansion.ReplaceHandle(null);
        }
        _expansionsByPath.Clear();
    }

    /// <summary>
    /// Lists the children of an expanded node again, eg. as it was dirtied. A listing in progress is marked as overtaken instead.
    /// </summary>
    /// <remarks>Runs in the update loop.</remarks>
    private bool RelistIfExpanded(NodePath path)
    {
        if (!_expansionsByPath.TryGetValue(path, out var expansion))
            return false;
        if (expansion.RunningQuery is not null)
        {
            expansion.IsOvertaken = true;
            return true;
        }
        var query = expansion.ListedQuery ?? expansion.FailedQuery;
        if (query is null)
            return false;
        _logger.LogDebug("Listing {Path} again, as it was dirtied or refreshed", path);
        StartListing(expansion, query);
        return true;
    }

    /// <summary>
    /// The expansion of one pinned path, merged from all its pins. Used in the update loop only.
    /// </summary>
    private sealed class ExpansionState(NodePath path, Node node)
    {
        /// <returns>The pinned path. The node may have been renamed away from it, which stops the expansion.</returns>
        public NodePath Path { get; } = path;

        public Node Node { get; } = node;

        /// <returns>Whether a changeset in its area arrived while a listing ran, so it runs again once applied.</returns>
        public bool IsOvertaken { get; set; }

        /// <returns>The query of the last listing that was applied, or <c>null</c> if none was.</returns>
        public ExpansionQuery? ListedQuery { get; set; }

        /// <returns>The Facets the children of the last listing were created and are retained with.</returns>
        public FacetFilter KeptFacets { get; set; } = FacetFilter.None;

        /// <returns>The query of the listing in progress, or <c>null</c>.</returns>
        public ExpansionQuery? RunningQuery { get; set; }

        /// <returns>The query of the last listing if it failed, so it is not listed again by itself.</returns>
        public ExpansionQuery? FailedQuery { get; set; }

        public CancellationTokenSource? Cancellation { get; set; }

        /// <returns>The children of the last listing, retained while the expansion lasts.</returns>
        public HashSet<CNode> Children { get; set; } = [];

        /// <summary>
        /// Keeps the handle of the last listing, disposing the one it replaces.
        /// </summary>
        public void ReplaceHandle(IDisposable? handle)
        {
            var oldHandle = _handle;
            _handle = handle;
            if (!ReferenceEquals(oldHandle, handle))
                oldHandle?.Dispose();
        }

        private IDisposable? _handle;
    }

    /// <summary>
    /// A child of a listing with the attempts for its other Facets, before it is applied.
    /// </summary>
    private sealed record ListedChild(NodePath Path, CNodeListEntry Entry, Task<IReadOnlyList<(string Facet, MaterializationAttemptResult Result)>> Attempts)
    {
        public void DisposeData()
        {
            NodeGraph.DisposeData(Entry.ImmediateFacets);
            if (!Attempts.IsCompletedSuccessfully)
                return;
            foreach (var (_, result) in Attempts.Result)
                result.Data?.Dispose();
        }
    }
}
