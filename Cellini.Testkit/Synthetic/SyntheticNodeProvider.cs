using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using Cellini.Core.Store;

namespace Cellini.Testkit.Synthetic;

/// <summary>
/// Root provider over a generated tree of folders and files, without touching the disk. Made for mass data, eg. a folder of 50,000 files.
/// </summary>
/// <remarks>
/// The tree is described by a <see cref="SyntheticFolder"/> as root. Listings are generated on first discovery and kept,
/// so later discoveries are cheap and return the same entries. Names, sizes, dates and types are random, but the same for every run.
/// Entries can be changed while a folder is observed, see <see cref="ChangeFiles"/>, like a file system watcher would report them.
/// </remarks>
public sealed class SyntheticNodeProvider : INodeRootProvider
{
    public const string SchemeName = "synthetic";

    public SyntheticNodeProvider(SyntheticFolder root)
    {
        _root = root;
    }

    public string Name => "Synthetic";

    public string Scheme => SchemeName;

    /// <summary>
    /// Number of children discoveries so far, for checks that a scenario did not discover more than expected
    /// </summary>
    public int ChildrenDiscoveryCount => Volatile.Read(ref _childrenDiscoveryCount);

    public NodeAttributes DescribeRoot() => new(_root.Name, IsContainer: true) { TypeDescription = FolderTypeDescription };

    /// <returns>The path of the folder reached from the root by <paramref name="folderNames"/>, eg. <c>synthetic:///huge</c></returns>
    public static NodePath GetPath(params string[] folderNames)
    {
        var path = NodePath.CreateRoot(SchemeName);
        foreach (var folderName in folderNames)
            path = path.Append(folderName);
        return path;
    }

    public ValueTask<NodeDescriptor?> DiscoverChildAsync(Node parent, string segment, CancellationToken cancellationToken)
    {
        var listing = GetListing(parent.Path);
        if (listing is null)
            return ValueTask.FromResult<NodeDescriptor?>(null);
        lock (_lock)
            return ValueTask.FromResult(listing.FirstOrDefault(descriptor => descriptor.Segment == segment));
    }

    public ValueTask<IReadOnlyList<NodeDescriptor>> DiscoverChildrenAsync(Node parent, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _childrenDiscoveryCount);
        var listing = GetListing(parent.Path)
            ?? throw new DirectoryNotFoundException($"'{parent.Path}' is not a folder of the synthetic tree.");
        lock (_lock)
            return ValueTask.FromResult<IReadOnlyList<NodeDescriptor>>([.. listing]);
    }

    public void StartObservingNode(Node node, INodeStore store)
    {
        lock (_lock)
            _observedNodesByPath[node.Path] = (node, store);
    }

    public void StopObservingNode(Node node)
    {
        lock (_lock)
        {
            if (_observedNodesByPath.TryGetValue(node.Path, out var observed) && observed.Node == node)
                _observedNodesByPath.Remove(node.Path);
        }
    }

    /// <summary>
    /// Adds and removes files of the folder at <paramref name="folderPath"/>, and reports the change if a visitor observes the folder
    /// </summary>
    /// <param name="addCount">Number of new files, named <c>added_N</c></param>
    /// <param name="removeCount">Number of files to remove, spread over the whole folder</param>
    public void ChangeFiles(NodePath folderPath, int addCount, int removeCount)
    {
        var listing = GetListing(folderPath) ?? throw new ArgumentException($"'{folderPath}' is not a folder of the synthetic tree.", nameof(folderPath));
        (Node Node, INodeStore Store) observed;
        lock (_lock)
        {
            var files = listing.Where(descriptor => !descriptor.Attributes.IsContainer).ToList();
            var step = removeCount > 0 ? Math.Max(1, files.Count / removeCount) : 0;
            for (var index = 0; index < removeCount && index * step < files.Count; index++)
                listing.Remove(files[index * step]);
            var random = new Random(HashCode.Combine(folderPath.ToString(), listing.Count, _changeCount++));
            for (var index = 0; index < addCount; index++)
                listing.Add(DescribeFile($"added_{_changeCount}_{index:D5}", random, hiddenShare: 0));
            if (!_observedNodesByPath.TryGetValue(folderPath, out observed))
                return;
        }
        observed.Store.InvalidateChildren(observed.Node);
    }

    /// <returns>The entries of the folder, generated on first use; <c>null</c> if there is no such folder</returns>
    private List<NodeDescriptor>? GetListing(NodePath path)
    {
        lock (_lock)
        {
            if (_listingsByPath.TryGetValue(path, out var listing))
                return listing;
            var folder = FindFolder(path);
            if (folder is null)
                return null;
            listing = Generate(folder, path);
            _listingsByPath.Add(path, listing);
            return listing;
        }
    }

    private SyntheticFolder? FindFolder(NodePath path)
    {
        var folder = _root;
        foreach (var segment in path.Segments)
        {
            folder = folder.Folders.FirstOrDefault(candidate => candidate.Name == segment.Name)
                ?? (TryGetGeneratedFolderIndex(segment.Name, out var index) && index < folder.GeneratedFolderCount ? new SyntheticFolder(segment.Name) : null);
            if (folder is null)
                return null;
        }
        return folder;
    }

    private static List<NodeDescriptor> Generate(SyntheticFolder folder, NodePath path)
    {
        // Seeded by the path, so every run and every folder gets the same entries
        var random = new Random(StableHash(path.ToString()));
        var entries = new List<NodeDescriptor>(folder.Folders.Count + folder.GeneratedFolderCount + folder.FileCount);
        foreach (var subfolder in folder.Folders)
            entries.Add(DescribeFolder(subfolder.Name, random, hiddenShare: 0));
        for (var index = 0; index < folder.GeneratedFolderCount; index++)
            entries.Add(DescribeFolder(GetGeneratedFolderName(index), random, folder.HiddenShare));
        for (var index = 0; index < folder.FileCount; index++)
        {
            var stem = $"{_fileStems[random.Next(_fileStems.Length)]}_{index:D5}";
            entries.Add(DescribeFile(stem, random, folder.HiddenShare));
        }
        return entries;
    }

    private static NodeDescriptor DescribeFolder(string name, Random random, double hiddenShare)
    {
        var attributes = new NodeAttributes(name, IsContainer: true)
        {
            ModifiedTime = PickModifiedTime(random),
            TypeDescription = FolderTypeDescription,
            IsHidden = random.NextDouble() < hiddenShare,
        };
        return new NodeDescriptor(name, attributes);
    }

    private static NodeDescriptor DescribeFile(string stem, Random random, double hiddenShare)
    {
        var extension = _fileExtensions[random.Next(_fileExtensions.Length)];
        var name = $"{stem}.{extension}";
        var attributes = new NodeAttributes(name, IsContainer: false)
        {
            // Mostly small files, some large ones, like a real folder
            Size = (long)Math.Pow(10, 1 + random.NextDouble() * 8),
            ModifiedTime = PickModifiedTime(random),
            TypeDescription = $"{extension.ToUpperInvariant()} File",
            IsHidden = random.NextDouble() < hiddenShare,
        };
        return new NodeDescriptor(name, attributes);
    }

    private static DateTimeOffset PickModifiedTime(Random random) => _newestModifiedTime - TimeSpan.FromMinutes(random.Next(0, 5 * 365 * 24 * 60));

    private static string GetGeneratedFolderName(int index) => $"{GeneratedFolderPrefix}{index:D5}";

    private static bool TryGetGeneratedFolderIndex(string name, out int index)
    {
        index = -1;
        return name.StartsWith(GeneratedFolderPrefix, StringComparison.Ordinal) && int.TryParse(name.AsSpan(GeneratedFolderPrefix.Length), out index);
    }

    // string.GetHashCode is randomized per process, which would change the data between runs
    private static int StableHash(string text)
    {
        var hash = 17;
        foreach (var character in text)
            hash = unchecked(hash * 31 + character);
        return hash;
    }

    private const string FolderTypeDescription = "File folder";
    private const string GeneratedFolderPrefix = "Folder ";

    private readonly SyntheticFolder _root;
    private readonly Lock _lock = new();
    private readonly Dictionary<NodePath, List<NodeDescriptor>> _listingsByPath = [];
    private readonly Dictionary<NodePath, (Node Node, INodeStore Store)> _observedNodesByPath = [];
    private int _childrenDiscoveryCount;
    private int _changeCount;

    private static readonly DateTimeOffset _newestModifiedTime = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly string[] _fileStems = ["report", "photo", "invoice", "track", "notes", "backup", "scan", "draft", "export", "log"];
    private static readonly string[] _fileExtensions = ["txt", "jpg", "png", "pdf", "mp3", "flac", "docx", "xlsx", "zip", "log", "cs", "json"];
}
