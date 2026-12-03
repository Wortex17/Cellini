using System.Diagnostics.CodeAnalysis;

namespace Cellini.Core.Assets;

/// <summary>
/// Defines and deletes assets and their aliases, for modules that expose assets, eg. a facet provider. Implemented by the AssetServer. See design/AssetServer.md.
/// </summary>
/// <remarks>
/// Assets are bound to their GUIDs. Aliases are readable URIs, eg. <c>archive/icon</c>, that resolve to the GUID of an asset.
/// Modules should use temporary handles and dispose them when they stop, so what they contribute goes with them. Thread safe.
/// </remarks>
public interface IAssetHost
{
    /// <summary>
    /// Defines an asset with a new GUID, deleted once the returned handle is disposed
    /// </summary>
    /// <exception cref="ObjectDisposedException">When the host shut down.</exception>
    AssetHandle Define(AssetSource source);

    /// <summary>
    /// Defines an asset with a new GUID, kept until it is deleted by its GUID or the host shuts down
    /// </summary>
    /// <exception cref="ObjectDisposedException">When the host shut down.</exception>
    Guid DefinePermanent(AssetSource source);

    /// <summary>
    /// Deletes the asset with all aliases pointing to it, and disposes its loader or proxy. Its handles and those of its aliases become invalid.
    /// </summary>
    /// <returns><c>false</c> if no asset has the GUID</returns>
    bool Delete(Guid id);

    /// <summary>
    /// Defines <paramref name="alias"/> to resolve to the asset <paramref name="id"/>.
    /// An alias that exists already is a failure, which is logged, unless <paramref name="overrides"/> is set: then it points to the new asset, and handles of its old meaning become invalid.
    /// </summary>
    /// <param name="error">Why the alias was not defined, eg. it exists already or the asset does not</param>
    /// <exception cref="ArgumentException">When <paramref name="alias"/> is empty or has leading or trailing white space.</exception>
    bool TryDefineAlias(string alias, Guid id, bool overrides, [NotNullWhen(true)] out AssetAliasHandle? handle, [NotNullWhen(false)] out string? error);
}
