namespace Cellini.Core.Nodes;

/// <summary>
/// Data of a node as reported by its owner. Replaced as a whole, never mutated.
/// </summary>
/// <param name="DisplayName">Name to show to users. May differ from the path segment, eg. <c>Local Disk (C:)</c> for <c>C:</c>.</param>
/// <param name="IsContainer">Whether the node may have children, eg. a folder or drive.</param>
public sealed record NodeAttributes(string DisplayName, bool IsContainer)
{
    /// <returns>Content size in bytes, <c>null</c> if unknown or not applicable (eg. folders).</returns>
    public long? Size { get; init; }

    public DateTimeOffset? ModifiedTime { get; init; }

    /// <returns>A short, human readable kind, eg. <c>File folder</c> or <c>TXT File</c>.</returns>
    public string? TypeDescription { get; init; }

    public bool IsHidden { get; init; }

    /// <returns>Whether the node is a link to another location, eg. a symbolic link or junction.</returns>
    public bool IsLink { get; init; }
}
