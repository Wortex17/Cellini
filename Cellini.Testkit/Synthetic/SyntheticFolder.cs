namespace Cellini.Testkit.Synthetic;

/// <summary>
/// Describes a folder of a <see cref="SyntheticCanonicalNodeProvider"/>: how many files it has and which subfolders.
/// The files themselves are generated on first discovery, with stable names, sizes and dates.
/// </summary>
/// <param name="Name">The path segment of the folder</param>
/// <param name="FileCount">Number of generated files directly in the folder</param>
public sealed record SyntheticFolder(string Name, int FileCount = 0)
{
    /// <summary>
    /// The subfolders, besides the generated ones of <see cref="GeneratedFolderCount"/>
    /// </summary>
    public IReadOnlyList<SyntheticFolder> Folders { get; init; } = [];

    /// <summary>
    /// Number of generated, empty subfolders, named like <c>Folder 00042</c>
    /// </summary>
    public int GeneratedFolderCount { get; init; }

    /// <summary>
    /// Share of generated files and folders that are hidden, between 0 and 1
    /// </summary>
    public double HiddenShare { get; init; } = 0.02;
}
