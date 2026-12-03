namespace Cellini.Core.Imaging;

/// <summary>
/// An icon by name rather than an image, eg. the icon of a Facet. Names a Material Design icon, eg. <c>FolderZipOutline</c>; clients map it to their own icon set.
/// </summary>
/// <remarks>Used as asset data, see design/AssetServer.md, "Facet icons". Immutable, compared by value.</remarks>
public sealed record SymbolicIcon
{
    /// <returns>The name of the Material Design icon, eg. <c>FolderZipOutline</c></returns>
    public string Name { get; }

    /// <exception cref="ArgumentException">When <paramref name="name"/> is empty or white space.</exception>
    public SymbolicIcon(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    public override string ToString() => Name;
}
