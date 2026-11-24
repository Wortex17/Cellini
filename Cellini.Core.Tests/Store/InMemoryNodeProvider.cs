using Cellini.Core.Nodes;
using Cellini.Core.Store;

namespace Cellini.Core.Tests.Store;

/// <summary>
/// Root provider over an in-memory tree of folders (paths ending with '/') and files, eg. <c>a/</c>, <c>a/b.txt</c>.
/// </summary>
internal sealed class InMemoryNodeProvider : INodeRootProvider
{
    public string Name => "InMemory";

    public string Scheme => "mem";

    public HashSet<string> Entries { get; } = new(StringComparer.Ordinal);

    public HashSet<string> AccessDeniedFolders { get; } = new(StringComparer.Ordinal);

    public int ChildrenDiscoveryCount;

    public List<Node> ObservedNodes { get; } = [];

    public InMemoryNodeProvider(params string[] entries)
    {
        foreach (var entry in entries)
            Entries.Add(entry);
    }

    public NodeAttributes DescribeRoot() => new("Root", IsContainer: true);

    public ValueTask<NodeDescriptor?> DiscoverChildAsync(Node parent, string segment, CancellationToken cancellationToken)
    {
        var prefix = GetPrefix(parent);
        var descriptor = Entries.Contains(prefix + segment + "/") ? Describe(segment, isFolder: true)
            : Entries.Contains(prefix + segment) ? Describe(segment, isFolder: false)
            : null;
        return ValueTask.FromResult(descriptor);
    }

    public ValueTask<IReadOnlyList<NodeDescriptor>> DiscoverChildrenAsync(Node parent, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref ChildrenDiscoveryCount);
        var prefix = GetPrefix(parent);
        if (AccessDeniedFolders.Contains(prefix))
            throw new UnauthorizedAccessException($"Access to '{prefix}' is denied.");

        var descriptors = Entries
            .Where(entry => entry.StartsWith(prefix, StringComparison.Ordinal) && entry.Length > prefix.Length)
            .Select(entry => entry[prefix.Length..])
            .Where(rest => rest.IndexOf('/') < 0 || rest.IndexOf('/') == rest.Length - 1)
            .Select(rest => Describe(rest.TrimEnd('/'), rest.EndsWith('/')))
            .ToList();
        return ValueTask.FromResult<IReadOnlyList<NodeDescriptor>>(descriptors);
    }

    public void StartObservingNode(Node node, INodeStore store)
    {
        lock (ObservedNodes)
            ObservedNodes.Add(node);
    }

    public void StopObservingNode(Node node)
    {
        lock (ObservedNodes)
            ObservedNodes.Remove(node);
    }

    private static string GetPrefix(Node node) => string.Concat(node.Path.Segments.Select(segment => segment.Name + "/"));

    private static NodeDescriptor Describe(string name, bool isFolder) => new(name, new NodeAttributes(name, isFolder));
}
