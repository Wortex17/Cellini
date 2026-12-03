using Cellini.Core.Graph;

namespace Cellini.Lapidary.Archive;

/// <summary>
/// The data of an <c>archive</c> fnode: the archive itself, eg. <c>a.zip:archive:</c>, or an entry in it, eg. <c>a.zip:archive:/sub/x.txt</c>.
/// </summary>
/// <param name="entryPath">The path of the entry within the archive, with <c>/</c> as separator, eg. <c>sub/x.txt</c>. Empty for the archive itself.</param>
/// <param name="isDirectory">Whether it may contain further entries. Always <c>true</c> for the archive itself.</param>
/// <param name="size">The uncompressed size of a file entry, <c>null</c> for directories.</param>
/// <param name="modifiedTime">The write time stored for the entry, <c>null</c> for implicit directories and the archive itself.</param>
/// <remarks>
/// The archive itself is described like a folder, as it is browsed like one. Entries carry no hidden or link flags.
/// </remarks>
public sealed class ArchiveEntryData(string displayName, string entryPath, bool isDirectory, long? size = null, DateTimeOffset? modifiedTime = null)
    : FacetNodeData(displayName, FacetIconAssets.GetRef(Facet)), IEntryFacetData
{
    public const string Facet = "archive";

    public string EntryPath { get; } = entryPath;

    public bool IsDirectory { get; } = isDirectory;

    public long? Size { get; } = size;

    public DateTimeOffset? ModifiedTime { get; } = modifiedTime;

    /// <returns>Whether this is the archive itself rather than an entry in it.</returns>
    public bool IsArchiveRoot => EntryPath.Length == 0;

    bool IEntryFacetData.IsContainer => IsDirectory;

    /// <returns><c>Compressed Folder</c> for the archive itself, else like files and folders on disk, eg. <c>TXT File</c>.</returns>
    public string TypeDescription { get; } = isDirectory
        ? entryPath.Length == 0 ? "Compressed Folder" : EntryTypeDescriptions.Folder
        : EntryTypeDescriptions.DescribeFile(entryPath);

    bool IEntryFacetData.IsHidden => false;

    bool IEntryFacetData.IsLink => false;
}
