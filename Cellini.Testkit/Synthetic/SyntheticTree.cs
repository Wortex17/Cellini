using Cellini.Core.VFS;

namespace Cellini.Testkit.Synthetic;

/// <summary>
/// The generated entries of a tree described by a <see cref="SyntheticFolder"/>, as the VFS would list them. Thread safe.
/// </summary>
/// <remarks>
/// Listings are generated on first use and kept, so later uses are cheap and return the same entries.
/// Names, sizes, dates and types are random, but the same for every run. Folders are addressed by the names from the root down.
/// Generates like <see cref="SyntheticNodeProvider"/>, which it replaces once the old node store is gone.
/// </remarks>
internal sealed class SyntheticTree(SyntheticFolder root)
{
    public SyntheticFolder Root { get; } = root;

    /// <returns>A snapshot of the entries of the folder, or <c>null</c> if there is no such folder.</returns>
    public IReadOnlyList<VFSEntry>? TryList(IReadOnlyList<string> folderNames)
    {
        lock (_lock)
            return GetListing(folderNames) is { } listing ? [.. listing] : null;
    }

    /// <returns>The entry at <paramref name="names"/>, or <c>null</c>. The root has none.</returns>
    public VFSEntry? TryGetEntry(IReadOnlyList<string> names)
    {
        if (names.Count == 0)
            return null;
        lock (_lock)
            return GetListing([.. names.Take(names.Count - 1)])?.FirstOrDefault(entry => entry.Name == names[^1]);
    }

    /// <summary>
    /// Adds and removes files of a folder.
    /// </summary>
    /// <param name="addCount">Number of new files, named <c>added_N</c>.</param>
    /// <param name="removeCount">Number of files to remove, spread over the whole folder.</param>
    /// <returns>The names of the added and of the removed files.</returns>
    /// <exception cref="ArgumentException">When there is no such folder.</exception>
    public (IReadOnlyList<string> Added, IReadOnlyList<string> Removed) ChangeFiles(IReadOnlyList<string> folderNames, int addCount, int removeCount)
    {
        lock (_lock)
        {
            var listing = GetListing(folderNames) ?? throw new ArgumentException($"'{string.Join('/', folderNames)}' is not a folder of the synthetic tree.", nameof(folderNames));
            var files = listing.Where(entry => !entry.IsContainer).ToList();
            var step = removeCount > 0 ? Math.Max(1, files.Count / removeCount) : 0;
            var removed = new List<string>();
            for (var index = 0; index < removeCount && index * step < files.Count; index++)
            {
                listing.Remove(files[index * step]);
                removed.Add(files[index * step].Name);
            }

            var random = new Random(HashCode.Combine(string.Join('/', folderNames), listing.Count, _changeCount++));
            var added = new List<string>();
            for (var index = 0; index < addCount; index++)
            {
                var file = DescribeFile($"added_{_changeCount}_{index:D5}", random, hiddenShare: 0);
                listing.Add(file);
                added.Add(file.Name);
            }
            return (added, removed);
        }
    }

    /// <remarks>Must be called under the lock.</remarks>
    private List<VFSEntry>? GetListing(IReadOnlyList<string> folderNames)
    {
        var key = string.Join('/', folderNames);
        if (_listingsByPath.TryGetValue(key, out var listing))
            return listing;
        var folder = FindFolder(folderNames);
        if (folder is null)
            return null;
        listing = Generate(folder, key);
        _listingsByPath.Add(key, listing);
        return listing;
    }

    private SyntheticFolder? FindFolder(IReadOnlyList<string> folderNames)
    {
        var folder = Root;
        foreach (var name in folderNames)
        {
            folder = folder.Folders.FirstOrDefault(candidate => candidate.Name == name)
                ?? (TryGetGeneratedFolderIndex(name, out var index) && index < folder.GeneratedFolderCount ? new SyntheticFolder(name) : null);
            if (folder is null)
                return null;
        }
        return folder;
    }

    private static List<VFSEntry> Generate(SyntheticFolder folder, string key)
    {
        var random = new Random(StableHash(key));
        var entries = new List<VFSEntry>(folder.Folders.Count + folder.GeneratedFolderCount + folder.FileCount);
        foreach (var subfolder in folder.Folders)
            entries.Add(DescribeFolder(subfolder.Name, random, hiddenShare: 0));
        for (var index = 0; index < folder.GeneratedFolderCount; index++)
            entries.Add(DescribeFolder(GetGeneratedFolderName(index), random, folder.HiddenShare));
        for (var index = 0; index < folder.FileCount; index++)
            entries.Add(DescribeFile($"{_fileStems[random.Next(_fileStems.Length)]}_{index:D5}", random, folder.HiddenShare));
        return entries;
    }

    private static VFSEntry DescribeFolder(string name, Random random, double hiddenShare)
    {
        return new VFSEntry(name, VFSEntryKind.Directory)
        {
            ModifiedTime = PickModifiedTime(random),
            Attributes = FileAttributes.Directory | (random.NextDouble() < hiddenShare ? FileAttributes.Hidden : 0),
        };
    }

    private static VFSEntry DescribeFile(string stem, Random random, double hiddenShare)
    {
        var extension = _fileExtensions[random.Next(_fileExtensions.Length)];
        return new VFSEntry($"{stem}.{extension}", VFSEntryKind.File)
        {
            // Mostly small files, some large ones, like a real folder
            Size = (long)Math.Pow(10, 1 + random.NextDouble() * 8),
            ModifiedTime = PickModifiedTime(random),
            Attributes = random.NextDouble() < hiddenShare ? FileAttributes.Hidden : FileAttributes.Normal,
        };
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

    private const string GeneratedFolderPrefix = "Folder ";

    private readonly Lock _lock = new();
    private readonly Dictionary<string, List<VFSEntry>> _listingsByPath = [];
    private int _changeCount;

    private static readonly DateTimeOffset _newestModifiedTime = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly string[] _fileStems = ["report", "photo", "invoice", "track", "notes", "backup", "scan", "draft", "export", "log"];
    private static readonly string[] _fileExtensions = ["txt", "jpg", "png", "pdf", "mp3", "flac", "docx", "xlsx", "zip", "log", "cs", "json"];
}
