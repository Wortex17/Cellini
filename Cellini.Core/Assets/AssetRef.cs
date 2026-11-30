namespace Cellini.Core.Assets;

/// <summary>
/// A reference to an asset of the AssetServer, by its GUID or by an alias, eg. <c>music/icon.png</c>. Immutable, compared by value.
/// </summary>
/// <remarks>
/// Assets that cross the boundary between Core and clients are passed as references, and clients fetch them. See design/AssetServer.md.
/// The AssetServer that resolves references does not exist yet.
/// </remarks>
public sealed record AssetRef
{
    /// <returns>The GUID of the asset, or <c>null</c> if referenced by <see cref="Alias"/>.</returns>
    public Guid? Id { get; }

    /// <returns>The alias of the asset, or <c>null</c> if referenced by <see cref="Id"/>.</returns>
    public string? Alias { get; }

    private AssetRef(Guid? id, string? alias)
    {
        Id = id;
        Alias = alias;
    }

    /// <exception cref="ArgumentException">When <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
    public static AssetRef FromId(Guid id)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("An asset GUID must not be empty.", nameof(id));
        return new AssetRef(id, null);
    }

    /// <exception cref="ArgumentException">When <paramref name="alias"/> is empty or white space.</exception>
    public static AssetRef FromAlias(string alias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        return new AssetRef(null, alias);
    }

    public override string ToString() => Alias ?? Id!.Value.ToString();
}
