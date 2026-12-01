using Cellini.Core.NodeGraphR2;

namespace Cellini.Core.Actions;

/// <summary>
/// Finds the actions for a set of nodes, eg. for a selection's context menu or for Enter.
/// Clients only talk to the resolver, not to where the actions come from, eg. the desktop shell or Facet extensions.
/// </summary>
/// <remarks>
/// Thread-safe. One instance per application, shared by all clients. Caches its results as it sees fit.
/// A web client would ask it once per request, eg. <c>POST /actions</c> with the node paths.
/// </remarks>
public interface INodeActionResolver
{
    /// <returns>The actions for <paramref name="nodes"/> in <paramref name="context"/>, ordered by <see cref="NodeAction.Order"/>; none for no nodes</returns>
    ValueTask<IReadOnlyList<NodeAction>> GetActionsAsync(IReadOnlyList<INode> nodes, NodeActionContext context, CancellationToken cancellationToken = default);
}
