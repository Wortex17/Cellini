using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Actions;

/// <summary>
/// Offers to browse containers: entering a single one in the context's browser (<see cref="NodeActionIds.Enter"/>),
/// or opening several in new browsers (<see cref="NodeActionIds.OpenInNewBrowsers"/>), which asks first. Both are default actions.
/// Offers to browse into a single node that is no container as one of the Facets with private trees it has or could have,
/// eg. "Browse as archive" for a zip file (<see cref="NodeActionIds.BrowseAs"/>). The first of them is a default action.
/// </summary>
/// <remarks>
/// The browser's own location is left out, as entering it would change nothing.
/// Containers are read as entries, see <see cref="EntryNodes"/>, so folders in private trees, eg. in archives, are entered like folders on disk.
/// Facets with private trees are probed through the graph, see <see cref="INodeGraph.PrivateTreeFacets"/>.
/// </remarks>
public sealed class BrowsingNodeActionProvider : INodeActionProvider
{
    public BrowsingNodeActionProvider(ILogger<BrowsingNodeActionProvider> logger)
    {
        _logger = logger;
    }

    public string Name => "Browsing";

    public async ValueTask<IReadOnlyList<NodeAction>> GetActionsAsync(IReadOnlyList<INode> nodes, NodeActionContext context, CancellationToken cancellationToken)
    {
        if (context.Browser is not { } browser)
            return [];

        IReadOnlyList<INode> containers = [.. nodes.Where(node => EntryNodes.IsContainer(node) && EntryNodes.GetEnterPath(node) != browser.LocationPath)];
        if (containers.Count == 1)
            return [CreateEnterAction(browser, containers)];
        if (containers.Count > 1)
            return context.BrowserHost is { } host ? [CreateOpenInNewBrowsersAction(host, containers)] : [];
        if (nodes is [ICNode { IsDetached: false } cnode] && !EntryNodes.IsContainer(cnode))
            return await CreateBrowseAsActionsAsync(browser, cnode, cancellationToken);
        return [];
    }

    private NodeAction CreateEnterAction(INodeGraphBrowser browser, IReadOnlyList<INode> containers)
    {
        return new NodeAction(NodeActionIds.Enter, "Enter", containers, (targets, _) =>
        {
            var path = EntryNodes.GetEnterPath(targets[0]);
            _logger.LogInformation("Entering {Path}", path);
            return browser.NavigateAsync(path);
        })
        {
            IconName = "FolderOpenOutline",
            IsDefault = true,
            Order = NodeActionOrders.Enter,
        };
    }

    private NodeAction CreateOpenInNewBrowsersAction(INodeGraphBrowserHost host, IReadOnlyList<INode> containers)
    {
        return new NodeAction(NodeActionIds.OpenInNewBrowsers, "Open in new windows", containers, (targets, _) =>
        {
            var paths = targets.Select(EntryNodes.GetEnterPath).ToList();
            _logger.LogInformation("Opening {NodeCount} new browsers at {Paths}", paths.Count, paths);
            foreach (var path in paths)
                host.OpenBrowser(path);
            return Task.CompletedTask;
        })
        {
            Detail = $"{containers.Count} folders",
            IconName = "OpenInNew",
            IsDefault = true,
            Order = NodeActionOrders.Enter,
            ConfirmationQuestion = $"Open {containers.Count} folders in new windows?",
        };
    }

    /// <returns>One action per Facet with a private tree the cnode has or could have, the first of them default</returns>
    private async Task<IReadOnlyList<NodeAction>> CreateBrowseAsActionsAsync(INodeGraphBrowser browser, ICNode cnode, CancellationToken cancellationToken)
    {
        var actions = new List<NodeAction>();
        foreach (var facet in browser.Graph.PrivateTreeFacets)
        {
            var fnodePath = cnode.Path.SwitchContext(facet);
            if (cnode.GetFNode(facet) is null && !await browser.Graph.CanMaterializeAsync(fnodePath, cancellationToken: cancellationToken))
                continue;
            actions.Add(new NodeAction(NodeActionIds.BrowseAs(facet), $"Browse as {facet}", [cnode], (_, _) =>
            {
                _logger.LogInformation("Browsing {Path} as {Facet}", cnode.Path, facet);
                return browser.NavigateAsync(fnodePath);
            })
            {
                IconName = "FolderOpenOutline",
                Icon = browser.Graph.GetFacetIcon(facet),
                IsDefault = actions.Count == 0,
                Order = NodeActionOrders.Enter,
            });
        }
        return actions;
    }

    private readonly ILogger<BrowsingNodeActionProvider> _logger;
}
