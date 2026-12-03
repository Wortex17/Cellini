using Cellini.Core.Assets;
using Cellini.Core.Graph;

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

    /// <summary>
    /// What the action hands the nodes to, eg. the application opening them; <c>null</c> if it names none
    /// </summary>
    /// <remarks>
    /// Its <see cref="NodeActionTarget.Name"/> ends <see cref="Label"/>, so clients may show the target's icon in front of it, see <see cref="LabelBeforeTarget"/>.
    /// Clients showing text only use <see cref="Label"/> as it is.
    /// </remarks>
    public NodeActionTarget? Target
    {
        get => _target;
        init
        {
            if (value is not null && !Label.EndsWith(value.Name, StringComparison.Ordinal))
                throw new ArgumentException($"The label '{Label}' of the action {Id} does not end with the name of its target '{value.Name}'. End the label with the target's name.", nameof(Target));
            _target = value;
        }
    }

    /// <returns>The <see cref="Label"/> without the <see cref="Target"/>'s name, eg. <c>Open with</c>; the whole label if there is no target</returns>
    public string LabelBeforeTarget => Target is null ? Label : Label[..^Target.Name.Length].TrimEnd();

    /// <returns>Further information to show along the label, eg. the applications that open the files; <c>null</c> for none</returns>
    public string? Detail { get; init; }

    /// <returns>The name of a Material Design icon, eg. <c>OpenInApp</c>; <c>null</c> for none. Shown unless <see cref="Icon"/> is set.</returns>
    public string? IconName { get; init; }

    /// <returns>The icon as an asset, eg. the icon of a Facet, whose data is a <see cref="Imaging.SymbolicIcon"/> or an <see cref="Imaging.EncodedImage"/>; <c>null</c> to show <see cref="IconName"/></returns>
    public AssetRef? Icon { get; init; }

    /// <returns>Whether the action runs on Enter or a double click</returns>
    public bool IsDefault { get; init; }

    /// <returns>Where the action is listed, lower first; see <see cref="NodeActionOrders"/></returns>
    public int Order { get; init; }

    /// <returns>The nodes the action applies to; part of the nodes it was resolved for, eg. only the files</returns>
    public IReadOnlyList<INode> Nodes { get; }

    /// <summary>
    /// The question to ask before running the action on several nodes, eg. <c>Open 3 folders in new windows?</c>; <c>null</c> to run without asking
    /// </summary>
    /// <remarks>
    /// Asking is up to the client. It may offer to run the action on single nodes, see <see cref="ExecuteAsync(IReadOnlyList{INode}, CancellationToken)"/>.
    /// </remarks>
    public string? ConfirmationQuestion { get; init; }

    /// <param name="execute">Runs the action on the given nodes, which are <paramref name="nodes"/> or part of them</param>
    public NodeAction(string id, string label, IReadOnlyList<INode> nodes, Func<IReadOnlyList<INode>, CancellationToken, Task> execute)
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
    public Task ExecuteAsync(IReadOnlyList<INode> nodes, CancellationToken cancellationToken = default)
    {
        foreach (var node in nodes)
        {
            if (!Nodes.Contains(node))
                throw new ArgumentException($"The node {node} is not one of the nodes of the action {Id}. Pass only nodes of {nameof(Nodes)}.", nameof(nodes));
        }
        return _execute(nodes, cancellationToken);
    }

    public override string ToString() => $"{Id} ({Nodes.Count} nodes)";

    /// <returns>A copy of this action that is no default action, eg. when an earlier default action covers its nodes already</returns>
    internal NodeAction AsNonDefault()
    {
        return new NodeAction(Id, Label, Nodes, _execute)
        {
            Target = Target,
            Detail = Detail,
            IconName = IconName,
            Icon = Icon,
            IsDefault = false,
            Order = Order,
            ConfirmationQuestion = ConfirmationQuestion,
        };
    }

    private readonly Func<IReadOnlyList<INode>, CancellationToken, Task> _execute;
    private readonly NodeActionTarget? _target;
}
