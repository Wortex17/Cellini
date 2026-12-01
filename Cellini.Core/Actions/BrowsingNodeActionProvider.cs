using Cellini.Core.NodeGraphR2;
using Cellini.Core.NodeGraphR2.FileSystem;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Actions;

/// <summary>
/// Offers to browse containers: entering a single one in the context's browser (<see cref="NodeActionIds.Enter"/>),
/// or opening several in new browsers (<see cref="NodeActionIds.OpenInNewBrowsers"/>), which asks first. Both are default actions.
/// </summary>
/// <remarks>The browser's own location is left out, as entering it would change nothing.</remarks>
public sealed class BrowsingNodeActionProvider : INodeActionProvider
{
    public BrowsingNodeActionProvider(ILogger<BrowsingNodeActionProvider> logger)
    {
        _logger = logger;
    }

    public string Name => "Browsing";

    public ValueTask<IReadOnlyList<NodeAction>> GetActionsAsync(IReadOnlyList<INode> nodes, NodeActionContext context, CancellationToken cancellationToken)
    {
        if (context.Browser is not { } browser)
            return ValueTask.FromResult<IReadOnlyList<NodeAction>>([]);

        IReadOnlyList<INode> containers = [.. nodes.Where(node => FsNodes.IsContainer(node) && node != browser.LocationNode)];
        if (containers.Count == 1)
        {
            var enter = new NodeAction(NodeActionIds.Enter, "Enter", containers, (targets, _) =>
            {
                _logger.LogInformation("Entering {Path}", targets[0].Path);
                return browser.NavigateAsync(targets[0].Path);
            })
            {
                IconName = "FolderOpenOutline",
                IsDefault = true,
                Order = NodeActionOrders.Enter,
            };
            return ValueTask.FromResult<IReadOnlyList<NodeAction>>([enter]);
        }

        if (containers.Count > 1 && context.BrowserHost is { } host)
        {
            var openInNewBrowsers = new NodeAction(NodeActionIds.OpenInNewBrowsers, "Open in new windows", containers, (targets, _) =>
            {
                _logger.LogInformation("Opening {NodeCount} new browsers at {Paths}", targets.Count, targets.Select(target => target.Path));
                foreach (var target in targets)
                    host.OpenBrowser(target.Path);
                return Task.CompletedTask;
            })
            {
                Detail = $"{containers.Count} folders",
                IconName = "OpenInNew",
                IsDefault = true,
                Order = NodeActionOrders.Enter,
                ConfirmationQuestion = $"Open {containers.Count} folders in new windows?",
            };
            return ValueTask.FromResult<IReadOnlyList<NodeAction>>([openInNewBrowsers]);
        }

        return ValueTask.FromResult<IReadOnlyList<NodeAction>>([]);
    }

    private readonly ILogger<BrowsingNodeActionProvider> _logger;
}
