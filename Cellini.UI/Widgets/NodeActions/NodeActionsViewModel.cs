using System.Collections.ObjectModel;
using Cellini.Core.Actions;
using Cellini.Core.Assets;
using Cellini.Core.Graph;
using Cellini.UI.Assets;
using Cellini.UI.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Cellini.UI.Widgets.NodeActions;

/// <summary>
/// The actions of a set of nodes, eg. the selection or the location: as menu entries and as the default action Enter runs.
/// Resolves them via a <see cref="INodeActionResolver"/> whenever the nodes change.
/// </summary>
/// <remarks>Use from the UI thread.</remarks>
public sealed class NodeActionsViewModel : ObservableObject, IDisposable
{
    public IReadOnlyList<INode> Nodes { get; private set; } = [];

    public bool HasNodes => Nodes.Count > 0;

    /// <returns>The actions of <see cref="Nodes"/>; those of the previous nodes while <see cref="IsResolving"/></returns>
    public IReadOnlyList<NodeAction> Actions { get; private set; } = [];

    public bool IsResolving
    {
        get => _isResolving;
        private set => SetProperty(ref _isResolving, value);
    }

    /// <summary>
    /// The actions as menu entries, the default ones highlighted; a hint if there are none (yet)
    /// </summary>
    public ObservableCollection<NodeActionMenuItemViewModel> MenuItems { get; } = [];

    public bool HasDefaultAction => _defaultActions.Count > 0;

    /// <returns>What Enter does, eg. <c>Open with Notepad++</c>, or <c>Open</c> if it runs several actions; empty if nothing</returns>
    public string DefaultActionLabel => DefaultActionDisplay?.Label ?? "";

    /// <summary>
    /// What Enter does, as a button running <see cref="RunDefaultActionsCommand"/> shows it: icon, label and the target's icon, eg. of the application;
    /// <c>Open</c> if it runs several actions, <c>null</c> if nothing
    /// </summary>
    public NodeActionMenuItemViewModel? DefaultActionDisplay { get; private set; }

    /// <returns>The default actions in full, eg. as tool tip of a button showing <see cref="DefaultActionLabel"/></returns>
    public string DefaultActionDescription => string.Join(Environment.NewLine, _defaultActions.Select(action => action.Detail is null ? action.Label : $"{action.Label} ({action.Detail})"));

    /// <summary>
    /// Runs the default actions of <see cref="Nodes"/>, like Enter, once they are resolved
    /// </summary>
    public IAsyncRelayCommand RunDefaultActionsCommand { get; }

    /// <param name="assetProvider">Fetches the icons of the actions' targets, eg. of applications</param>
    public NodeActionsViewModel(INodeActionResolver resolver, NodeActionContext context, NodeActionRunner runner, IAssetProvider assetProvider, IUIDispatcher dispatcher,
        ILogger<NodeActionsViewModel> logger)
    {
        _resolver = resolver;
        _assetProvider = assetProvider;
        _context = context;
        _runner = runner;
        _dispatcher = dispatcher;
        _logger = logger;
        RunDefaultActionsCommand = new AsyncRelayCommand(RunDefaultActionsAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        UpdateMenuItems();
    }

    /// <summary>
    /// Shows the actions of <paramref name="nodes"/> from now on. Resolves them in the background, cancelling a resolution still running for the previous nodes.
    /// </summary>
    public void SetNodes(IReadOnlyList<INode> nodes)
    {
        if (nodes.SequenceEqual(Nodes))
            return;
        _resolutionCancellation?.Cancel();
        _resolutionCancellation?.Dispose();
        _resolutionCancellation = null;
        Nodes = nodes;
        OnPropertyChanged(nameof(Nodes));
        OnPropertyChanged(nameof(HasNodes));

        if (nodes.Count == 0)
        {
            _resolution = Task.FromResult<IReadOnlyList<NodeAction>>([]);
            ApplyActions([]);
            return;
        }
        _resolutionCancellation = new CancellationTokenSource();
        IsResolving = true;
        _resolution = ResolveAsync(nodes, _resolutionCancellation.Token);
        // A cached resolution is done already and applied itself; otherwise show that it is running
        if (!_resolution.IsCompleted)
            UpdateMenuItems();
    }

    /// <summary>
    /// Runs the default actions of <see cref="Nodes"/>, waiting for a resolution still running
    /// </summary>
    public async Task RunDefaultActionsAsync()
    {
        var actions = await _resolution;
        await _runner.RunAsync([.. actions.Where(action => action.IsDefault)]);
    }

    /// <summary>
    /// Runs the default actions of other nodes than <see cref="Nodes"/>, eg. of a double-clicked item while others are selected
    /// </summary>
    public async Task RunDefaultActionsAsync(IReadOnlyList<INode> nodes)
    {
        var actions = await _resolver.GetActionsAsync(nodes, _context);
        await _runner.RunAsync([.. actions.Where(action => action.IsDefault)]);
    }

    public void Dispose()
    {
        _resolutionCancellation?.Cancel();
        _resolutionCancellation?.Dispose();
        _resolutionCancellation = null;
    }

    private async Task<IReadOnlyList<NodeAction>> ResolveAsync(IReadOnlyList<INode> nodes, CancellationToken cancellationToken)
    {
        IReadOnlyList<NodeAction> actions;
        try
        {
            actions = await _resolver.GetActionsAsync(nodes, _context, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return [];
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not resolve the actions of {NodeCount} nodes", nodes.Count);
            actions = [];
        }
        _dispatcher.RunOrPost(() =>
        {
            if (!cancellationToken.IsCancellationRequested)
                ApplyActions(actions);
        });
        return actions;
    }

    private void ApplyActions(IReadOnlyList<NodeAction> actions)
    {
        Actions = actions;
        _defaultActions = [.. actions.Where(action => action.IsDefault)];
        DefaultActionDisplay = _defaultActions switch
        {
            [] => null,
            [var single] => NodeActionMenuItemViewModel.FromAction(single, RunDefaultActionsCommand, FetchAsset),
            _ => new NodeActionMenuItemViewModel("Open", null, "OpenInApp", true, RunDefaultActionsCommand),
        };
        IsResolving = false;
        OnPropertyChanged(nameof(Actions));
        OnPropertyChanged(nameof(HasDefaultAction));
        OnPropertyChanged(nameof(DefaultActionLabel));
        OnPropertyChanged(nameof(DefaultActionDisplay));
        OnPropertyChanged(nameof(DefaultActionDescription));
        UpdateMenuItems();
    }

    private void UpdateMenuItems()
    {
        MenuItems.Clear();
        if (IsResolving)
        {
            MenuItems.Add(NodeActionMenuItemViewModel.CreateHint("Loading…"));
            return;
        }
        foreach (var action in Actions)
        {
            var command = new AsyncRelayCommand(() => _runner.RunAsync([action]), AsyncRelayCommandOptions.AllowConcurrentExecutions);
            MenuItems.Add(NodeActionMenuItemViewModel.FromAction(action, command, FetchAsset));
        }
        if (MenuItems.Count == 0)
            MenuItems.Add(NodeActionMenuItemViewModel.CreateHint("No actions"));
    }

    private AssetViewModel FetchAsset(AssetRef reference) => new(reference, _assetProvider, _dispatcher, _logger);

    private readonly INodeActionResolver _resolver;
    private readonly IAssetProvider _assetProvider;
    private readonly NodeActionContext _context;
    private readonly NodeActionRunner _runner;
    private readonly IUIDispatcher _dispatcher;
    private readonly ILogger<NodeActionsViewModel> _logger;
    private Task<IReadOnlyList<NodeAction>> _resolution = Task.FromResult<IReadOnlyList<NodeAction>>([]);
    private CancellationTokenSource? _resolutionCancellation;
    private IReadOnlyList<NodeAction> _defaultActions = [];
    private bool _isResolving;
}
