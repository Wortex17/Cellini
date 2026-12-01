using Cellini.Core.NodeGraphR2;

namespace Cellini.Core.Actions;

/// <summary>
/// Offers actions for nodes, eg. the desktop shell's "open" or a Facet's own actions. Collected by a <see cref="INodeActionResolver"/>.
/// </summary>
/// <remarks>
/// Providers are asked for every resolution the resolver has not cached, so they should be cheap.
/// They may throw; the resolver logs that and goes on without their actions.
/// </remarks>
public interface INodeActionProvider
{
    /// <returns>A name for diagnostics, eg. <c>DesktopShell</c></returns>
    string Name { get; }

    /// <returns>The actions this provider offers for <paramref name="nodes"/> in <paramref name="context"/>, none if it has nothing for them</returns>
    ValueTask<IReadOnlyList<NodeAction>> GetActionsAsync(IReadOnlyList<INode> nodes, NodeActionContext context, CancellationToken cancellationToken);
}
