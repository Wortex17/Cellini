using Cellini.Core.Nodes;

namespace Cellini.Core.Store;

/// <summary>
/// The provider owning the root of a <see cref="INodeStore"/>, and with it the core graph, eg. the VFS.
/// </summary>
public interface INodeRootProvider : INodeProvider
{
    /// <returns>The path scheme of the store, eg. <c>vfs</c></returns>
    string Scheme { get; }

    NodeAttributes DescribeRoot();
}
