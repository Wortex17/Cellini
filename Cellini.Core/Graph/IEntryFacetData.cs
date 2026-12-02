namespace Cellini.Core.Graph;

/// <summary>
/// Facet data that describes a file-like entry, eg. a file or folder on disk (<c>fs</c>) or in an archive (<c>archive</c>).
/// </summary>
/// <remarks>
/// Lets file browsing paradigms show and enter entries of any Facet that implements it, without knowing the Facet, see <see cref="FileSystem.EntryNodes"/>.
/// </remarks>
public interface IEntryFacetData : IFacetNodeData
{
    /// <returns>Whether it may contain further entries, eg. a folder, a drive or the root of an archive.</returns>
    bool IsContainer { get; }

    /// <returns>The size in bytes, or <c>null</c> if unknown or not applicable, eg. for folders.</returns>
    long? Size { get; }

    /// <returns>The last write time, or <c>null</c> if unknown.</returns>
    DateTimeOffset? ModifiedTime { get; }

    /// <returns>A short, human readable kind, eg. <c>File folder</c> or <c>TXT File</c>, or <c>null</c> if unknown. See <see cref="EntryTypeDescriptions"/>.</returns>
    string? TypeDescription { get; }

    /// <returns>Whether it is hidden, eg. by an attribute or a leading dot.</returns>
    bool IsHidden { get; }

    /// <returns>Whether it is a link to another location, eg. a symbolic link or junction.</returns>
    bool IsLink { get; }
}
