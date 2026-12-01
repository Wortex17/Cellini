using Cellini.Core.NodeGraphR2;
using Cellini.Core.VFS;

namespace Cellini.Core.Tests.NodeGraphR2;

/// <summary>
/// A cnode provider over a fixed tree, delivering <c>fs</c> as immediate Facet. Applies the restriction <c>folders-only</c>.
/// </summary>
/// <remarks>
/// The tree is given as paths without <c>node:///</c>. Folders end with <c>/</c>, eg. <c>folder/album/</c>. Parents of every path are folders.
/// </remarks>
internal sealed class FakeCanonicalProvider : ICanonicalNodeProvider, INodeChangeReporter
{
    public const string FoldersOnly = "folders-only";

    public IReadOnlyCollection<string> ImmediateFacets { get; } = ["fs"];

    public string RootDisplayName => "Root";

    public event EventHandler<NodeChangeset>? ChangesetReported;

    /// <returns>The cnode paths listed so far, in order.</returns>
    public List<NodePath> Listings { get; } = [];

    /// <summary>
    /// When set, listings wait for it before answering, and honour cancellation while waiting.
    /// </summary>
    public TaskCompletionSource? Gate { get; set; }

    /// <returns>How many listings were cancelled while waiting at the <see cref="Gate"/>.</returns>
    public int CancelledCount => _cancelledCount;

    /// <summary>
    /// When set, listings of these cnode paths throw.
    /// </summary>
    public HashSet<NodePath> FailingPaths { get; } = [];

    public FakeCanonicalProvider(params string[] paths)
    {
        foreach (var path in paths)
            Add(path);
    }

    /// <summary>
    /// Adds a file, or a folder if <paramref name="path"/> ends with <c>/</c>, and its parent folders.
    /// </summary>
    public void Add(string path)
    {
        var isFolder = path.EndsWith('/');
        var names = path.TrimEnd('/').Split('/');
        var parent = NodePath.Root;
        for (var index = 0; index < names.Length; index++)
        {
            var isLast = index == names.Length - 1;
            lock (_tree)
            {
                if (!_tree.TryGetValue(parent, out var children))
                    _tree[parent] = children = [];
                children[names[index]] = !isLast || isFolder;
            }
            parent = parent.Append(names[index]);
        }
    }

    /// <summary>
    /// Reports <paramref name="changeset"/> to the graph, like a file watcher would.
    /// </summary>
    public void Report(NodeChangeset changeset) => ChangesetReported?.Invoke(this, changeset);

    public void Remove(string path)
    {
        var nodePath = NodePath.Parse("node:///" + path.TrimEnd('/'));
        lock (_tree)
            _tree.GetValueOrDefault(nodePath.Up()!)?.Remove(nodePath.Name);
    }

    public async ValueTask<CNodeList> ListAsync(NodePath cnodePath, ExpansionQuery query, IVFSReader vfsProbe, CancellationToken cancellationToken)
    {
        lock (Listings)
            Listings.Add(cnodePath);
        if (Gate is { } gate)
        {
            try
            {
                await gate.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Interlocked.Increment(ref _cancelledCount);
                throw;
            }
        }
        if (FailingPaths.Contains(cnodePath))
            throw new UnauthorizedAccessException($"Access to {cnodePath} is denied.");

        KeyValuePair<string, bool>[] children;
        lock (_tree)
            children = [.. _tree.GetValueOrDefault(cnodePath) ?? []];
        var entries = children
            .Where(child => child.Value || !query.HasRestriction(FoldersOnly))
            .Select(child => query.Filter.Contains("fs")
                ? new CNodeListEntry(child.Key, new ImmediateFacet("fs", new FakeFsData(child.Key, child.Value)))
                : new CNodeListEntry(child.Key));
        return CNodeList.Create(entries);
    }

    private readonly Dictionary<NodePath, Dictionary<string, bool>> _tree = [];
    private int _cancelledCount;
}

internal sealed class FakeFsData(string name, bool isFolder) : FacetNodeData(name)
{
    public bool IsFolder { get; } = isFolder;
}
