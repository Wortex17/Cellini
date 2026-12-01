using Cellini.Core.NodeGraphR2;

namespace Cellini.Lapidary.Archive;

/// <summary>
/// The data of an <c>archive</c> fnode: the archive itself, eg. <c>a.zip:archive:</c>, or an entry in it, eg. <c>a.zip:archive:/sub/x.txt</c>.
/// </summary>
/// <param name="entryPath">The path of the entry within the archive, with <c>/</c> as separator, eg. <c>sub/x.txt</c>. Empty for the archive itself.</param>
/// <param name="isDirectory">Whether it may contain further entries. Always <c>true</c> for the archive itself.</param>
/// <param name="size">The uncompressed size of a file entry, <c>null</c> for directories.</param>
/// <param name="modifiedTime">The write time stored for the entry, <c>null</c> for implicit directories and the archive itself.</param>
public sealed class ArchiveEntryData(string displayName, string entryPath, bool isDirectory, long? size = null, DateTimeOffset? modifiedTime = null) : FacetNodeData(displayName)
{
    public const string Facet = "archive";

    public string EntryPath { get; } = entryPath;

    public bool IsDirectory { get; } = isDirectory;

    public long? Size { get; } = size;

    public DateTimeOffset? ModifiedTime { get; } = modifiedTime;

    /// <returns>Whether this is the archive itself rather than an entry in it.</returns>
    public bool IsArchiveRoot => EntryPath.Length == 0;
}
