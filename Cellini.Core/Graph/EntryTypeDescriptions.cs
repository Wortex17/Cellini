namespace Cellini.Core.Graph;

/// <summary>
/// Explorer-like type descriptions of entries, shared by the Facets that implement <see cref="IEntryFacetData"/>, so they read alike.
/// </summary>
public static class EntryTypeDescriptions
{
    public const string Folder = "File folder";

    /// <returns>The description of a file by its extension, eg. <c>TXT File</c> for <c>notes.txt</c>, or <c>File</c> without one.</returns>
    public static string DescribeFile(string name)
    {
        return Path.GetExtension(name) is { Length: > 1 } extension ? $"{extension[1..].ToUpperInvariant()} File" : "File";
    }
}
