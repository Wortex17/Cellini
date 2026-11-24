using Cellini.Core.Nodes;

namespace Cellini.Core.Actions;

/// <summary>
/// Something a user can do with a set of nodes, eg. open files with their default applications or enter a folder.
/// Offered by a <see cref="INodeActionProvider"/>, collected by a <see cref="INodeActionResolver"/>.
/// </summary>
/// <remarks>
/// Bound to the nodes and the <see cref="NodeActionContext"/> it was resolved for. Resolve again when either changes.
/// Several actions of one resolution may be default actions, each for its own part of the nodes, eg. one opens the files and one enters the folder.
/// Running all of them is what Enter or a double click does.
/// </remarks>
public sealed class NodeAction
{
    /// <returns>A stable id, eg. <see cref="NodeActionIds.Enter"/>; the same for every resolution</returns>
    public string Id { get; }

    /// <returns>The name to show, eg. <c>Open with Notepad++</c></returns>
    public string Label { get; }

    /// <returns>Further information to show along the label, eg. the applications that open the files; <c>null</c> for none</returns>
    public string? Detail { get; init; }

    /// <returns>The name of a Material Design icon, eg. <c>OpenInApp</c>; <c>null</c> for none</returns>
    public string? IconName { get; init; }

    /// <returns>Whether the action runs on Enter or a double click</returns>
    public bool IsDefault { get; init; }

    /// <returns>Where the action is listed, lower first; see <see cref="NodeActionOrders"/></returns>
    public int Order { get; init; }

    /// <returns>The nodes the action applies to; part of the nodes it was resolved for, eg. only the files</returns>
    public IReadOnlyList<Node> Nodes { get; }

    /// <summary>
    /// The question to ask before running the action on several nodes, eg. <c>Open 3 folders in new windows?</c>; <c>null</c> to run without asking
    /// </summary>
    /// <remarks>
    /// Asking is up to the client. It may offer to run the action on single nodes, see <see cref="ExecuteAsync(IReadOnlyList{Node}, CancellationToken)"/>.
    /// </remarks>
    public string? ConfirmationQuestion { get; init; }

    /// <param name="execute">Runs the action on the given nodes, which are <paramref name="nodes"/> or part of them</param>
    public NodeAction(string id, string label, IReadOnlyList<Node> nodes, Func<IReadOnlyList<Node>, CancellationToken, Task> execute)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(label);
        Id = id;
        Label = label;
        Nodes = nodes;
        _execute = execute;
    }

    /// <summary>
    /// Runs the action on all of its <see cref="Nodes"/>
    /// </summary>
    public Task ExecuteAsync(CancellationToken cancellationToken = default) => _execute(Nodes, cancellationToken);

    /// <summary>
    /// Runs the action on part of its <see cref="Nodes"/>, eg. one of several folders to open in new windows
    /// </summary>
    /// <exception cref="ArgumentException">When <paramref name="nodes"/> holds a node that is not one of <see cref="Nodes"/></exception>
    public Task ExecuteAsync(IReadOnlyList<Node> nodes, CancellationToken cancellationToken = default)
    {
        foreach (var node in nodes)
        {
            if (!Nodes.Contains(node))
                throw new ArgumentException($"The node {node} is not one of the nodes of the action {Id}. Pass only nodes of {nameof(Nodes)}.", nameof(nodes));
        }
        return _execute(nodes, cancellationToken);
    }

    public override string ToString() => $"{Id} ({Nodes.Count} nodes)";

    private readonly Func<IReadOnlyList<Node>, CancellationToken, Task> _execute;
}
