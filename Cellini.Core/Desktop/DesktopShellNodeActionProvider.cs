using Cellini.Core.Actions;
using Cellini.Core.Nodes;
using Cellini.Core.VFS;

namespace Cellini.Core.Desktop;

/// <summary>
/// Offers the <see cref="IDesktopShell"/>'s actions for nodes with a native path:
/// opening files with their default applications (<see cref="NodeActionIds.OpenWithDefaultApplication"/>, a default action)
/// and revealing files and folders in the system's file manager (<see cref="NodeActionIds.Reveal"/>).
/// </summary>
public sealed class DesktopShellNodeActionProvider : INodeActionProvider
{
    public DesktopShellNodeActionProvider(IDesktopShell shell)
    {
        _shell = shell;
    }

    public string Name => "DesktopShell";

    public async ValueTask<IReadOnlyList<NodeAction>> GetActionsAsync(IReadOnlyList<Node> nodes, NodeActionContext context, CancellationToken cancellationToken)
    {
        var nativeNodes = nodes
            .Select(node => (Node: node, NativePath: VFSPaths.ToNativePath(node.Path)))
            .Where(entry => entry.NativePath is not null)
            .Select(entry => (entry.Node, NativePath: entry.NativePath!))
            .ToList();
        var actions = new List<NodeAction>();

        var files = nativeNodes.Where(entry => !entry.Node.Attributes.IsContainer).ToList();
        if (files.Count > 0)
            actions.Add(await CreateOpenActionAsync(files, cancellationToken));

        // The root has no folder to show it in
        var revealable = nativeNodes.Where(entry => entry.Node.Parent is not null).ToList();
        if (revealable.Count > 0)
        {
            actions.Add(new NodeAction(NodeActionIds.Reveal, _shell.RevealLabel, [.. revealable.Select(entry => entry.Node)],
                (targets, token) => _shell.RevealAsync(ToNativePaths(targets), token))
            {
                IconName = "FolderEyeOutline",
                Order = NodeActionOrders.Reveal,
            });
        }
        return actions;
    }

    private async Task<NodeAction> CreateOpenActionAsync(List<(Node Node, string NativePath)> files, CancellationToken cancellationToken)
    {
        var applications = new List<DesktopApplication?>();
        foreach (var file in files)
            applications.Add(await _shell.GetDefaultApplicationAsync(file.NativePath, cancellationToken));
        var distinctNames = applications.Select(application => application?.Name).Distinct(StringComparer.Ordinal).ToList();

        // Name the application only if it opens every file
        var singleApplication = distinctNames is [not null] ? applications[0] : null;
        var label = singleApplication is null ? "Open" : $"Open with {singleApplication.Name}";
        var knownNames = distinctNames.OfType<string>().ToList();
        return new NodeAction(NodeActionIds.OpenWithDefaultApplication, label, [.. files.Select(file => file.Node)],
            (targets, token) => _shell.OpenWithDefaultApplicationsAsync(ToNativePaths(targets), token))
        {
            Target = singleApplication is null ? null : new NodeActionTarget(singleApplication.Name, singleApplication.Icon),
            Detail = distinctNames.Count > 1 && knownNames.Count > 0 ? string.Join(", ", knownNames) : null,
            IconName = "OpenInApp",
            IsDefault = true,
            Order = NodeActionOrders.Open,
        };
    }

    private static IReadOnlyList<string> ToNativePaths(IReadOnlyList<Node> nodes) => [.. nodes.Select(node => VFSPaths.ToNativePath(node.Path)).OfType<string>()];

    private readonly IDesktopShell _shell;
}
