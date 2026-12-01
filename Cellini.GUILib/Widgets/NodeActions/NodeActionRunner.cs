using Cellini.Core.Actions;
using Cellini.Core.NodeGraphR2;
using Microsoft.Extensions.Logging;

namespace Cellini.GUILib.Widgets.NodeActions;

/// <summary>
/// Runs node actions for a client, asking first where an action wants that (<see cref="NodeAction.ConfirmationQuestion"/>), eg. before opening several windows
/// </summary>
/// <remarks>Use from the UI thread, as actions may navigate the browser or open windows.</remarks>
public sealed class NodeActionRunner
{
    /// <param name="confirmationPresenter">Asks the user; <c>null</c> if the client cannot, which skips actions that want to ask</param>
    public NodeActionRunner(INodeActionConfirmationPresenter? confirmationPresenter, ILogger<NodeActionRunner> logger)
    {
        _confirmationPresenter = confirmationPresenter;
        _logger = logger;
    }

    /// <summary>
    /// Runs <paramref name="actions"/> in order, eg. the default actions of a selection.
    /// Asks for all confirmations first: cancelling one runs none of the actions, skipping one runs the others.
    /// </summary>
    /// <remarks>Failing actions are logged; the others still run.</remarks>
    public async Task RunAsync(IReadOnlyList<NodeAction> actions)
    {
        var runs = new List<(NodeAction Action, IReadOnlyList<INode> Nodes)>();
        foreach (var action in actions)
        {
            if (action.ConfirmationQuestion is null || action.Nodes.Count < 2)
            {
                runs.Add((action, action.Nodes));
                continue;
            }
            if (_confirmationPresenter is null)
            {
                _logger.LogWarning("Skipping the action {ActionId}, as it asks before running and the client cannot ask", action.Id);
                continue;
            }

            var confirmation = new NodeActionConfirmationViewModel(action, ExecuteAsync);
            _logger.LogDebug("Asking before running the action {ActionId} on {NodeCount} nodes", action.Id, action.Nodes.Count);
            await _confirmationPresenter.ShowAsync(confirmation);
            switch (confirmation.Result)
            {
                case NodeActionConfirmationResult.Accepted:
                    if (confirmation.RemainingNodes.Count > 0)
                        runs.Add((action, confirmation.RemainingNodes));
                    break;
                case NodeActionConfirmationResult.Skipped:
                    _logger.LogInformation("The user skipped the action {ActionId}", action.Id);
                    break;
                default:
                    _logger.LogInformation("The user cancelled the action {ActionId} and {OtherActionCount} other actions", action.Id, actions.Count - 1);
                    return;
            }
        }

        foreach (var (action, nodes) in runs)
            await ExecuteAsync(action, nodes);
    }

    private async Task ExecuteAsync(NodeAction action, IReadOnlyList<INode> nodes)
    {
        _logger.LogInformation("Running the action {ActionId} on {NodeCount} nodes", action.Id, nodes.Count);
        try
        {
            await action.ExecuteAsync(nodes);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The action {ActionId} failed on {NodeCount} nodes", action.Id, nodes.Count);
        }
    }

    private readonly INodeActionConfirmationPresenter? _confirmationPresenter;
    private readonly ILogger<NodeActionRunner> _logger;
}
