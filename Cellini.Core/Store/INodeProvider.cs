using Cellini.Core.Nodes;

namespace Cellini.Core.Store;

/// <summary>
/// A component that owns nodes and discovers their children for a <see cref="INodeStore"/>.
/// </summary>
/// <remarks>
/// Providers describe nodes via <see cref="NodeDescriptor"/>s; the store creates and keeps the instances.
/// Discovery methods are called on background threads and may block on IO. They may throw the usual IO exceptions,
/// which the store maps via <see cref="NodeError.FromException"/>.
/// </remarks>
public interface INodeProvider
{
    /// <returns>A name for diagnostics, eg. <c>VFS</c></returns>
    string Name { get; }

    /// <summary>
    /// Describes the child of <paramref name="parent"/> named <paramref name="segment"/>, without listing all children.
    /// Used to resolve paths, ie. to self-discover the ancestors of a location.
    /// </summary>
    /// <remarks>Should return the canonical segment, eg. the actual casing on case-insensitive file systems.</remarks>
    /// <returns>The descriptor, or <c>null</c> if there is no such child.</returns>
    ValueTask<NodeDescriptor?> DiscoverChildAsync(Node parent, string segment, CancellationToken cancellationToken);

    /// <summary>
    /// Lists the current children of <paramref name="parent"/>.
    /// </summary>
    ValueTask<IReadOnlyList<NodeDescriptor>> DiscoverChildrenAsync(Node parent, CancellationToken cancellationToken);

    /// <summary>
    /// Called when a visitor starts needing the children of <paramref name="node"/>, ie. it became visited or expanded.
    /// The provider may now watch for changes and report them via <see cref="INodeStore.InvalidateChildren"/>.
    /// </summary>
    /// <remarks>Called under the store lock. Must be cheap, must not block and must not call back into the store synchronously.</remarks>
    void StartObservingNode(Node node, INodeStore store);

    /// <summary>
    /// Counterpart to <see cref="StartObservingNode"/>, with the same constraints. Also called when the node gets detached.
    /// </summary>
    void StopObservingNode(Node node);
}
