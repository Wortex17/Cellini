using Cellini.Core.Actions;
using Cellini.Core.NodeGraphR2;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.GUILib.Widgets.NodeActions;

/// <summary>
/// Asks whether to run an action on several nodes, eg. "Open 3 folders in new windows?", listing the nodes.
/// Each node can be run on alone; it is then marked as done and left out when accepting. Running a done node again runs it again.
/// </summary>
/// <remarks>Shown by a <see cref="INodeActionConfirmationPresenter"/>; completes once it has a <see cref="Result"/>.</remarks>
public sealed class NodeActionConfirmationViewModel : ObservableObject
{
    public NodeAction Action { get; }

    public string Question => Action.ConfirmationQuestion ?? $"{Action.Label}?";

    public IReadOnlyList<NodeActionConfirmationItemViewModel> Items { get; }

    /// <returns>The nodes not run on one by one yet, which <see cref="AcceptCommand"/> runs on</returns>
    public IReadOnlyList<INode> RemainingNodes => [.. Items.Where(item => !item.IsDone).Select(item => item.Node)];

    public string AcceptLabel
    {
        get
        {
            var remainingCount = Items.Count(item => !item.IsDone);
            if (remainingCount == Items.Count)
                return Action.Label;
            return remainingCount == 0 ? "Continue" : $"{Action.Label} ({remainingCount} left)";
        }
    }

    /// <returns>The user's answer, <c>null</c> while asking</returns>
    public NodeActionConfirmationResult? Result
    {
        get => _result;
        private set => SetProperty(ref _result, value);
    }

    public IRelayCommand AcceptCommand { get; }

    public IRelayCommand SkipCommand { get; }

    public IRelayCommand CancelCommand { get; }

    /// <summary>
    /// Raised once <see cref="Result"/> is set, ie. the confirmation should close
    /// </summary>
    public event EventHandler? Completed;

    /// <param name="execute">Runs the action on single nodes the user picks from <see cref="Items"/></param>
    public NodeActionConfirmationViewModel(NodeAction action, Func<NodeAction, IReadOnlyList<INode>, Task> execute)
    {
        Action = action;
        Items = [.. action.Nodes.Select(node => new NodeActionConfirmationItemViewModel(node, () => RunSingleAsync(node)))];
        _execute = execute;
        AcceptCommand = new RelayCommand(() => Complete(NodeActionConfirmationResult.Accepted));
        SkipCommand = new RelayCommand(() => Complete(NodeActionConfirmationResult.Skipped));
        CancelCommand = new RelayCommand(Cancel);
    }

    /// <summary>
    /// Answers with <see cref="NodeActionConfirmationResult.Cancelled"/>, unless answered already, eg. when the dialog is closed
    /// </summary>
    public void Cancel() => Complete(NodeActionConfirmationResult.Cancelled);

    private async Task RunSingleAsync(INode node)
    {
        if (Result is not null)
            return;
        Items.First(item => item.Node == node).IsDone = true;
        OnPropertyChanged(nameof(AcceptLabel));
        await _execute(Action, [node]);
    }

    private void Complete(NodeActionConfirmationResult result)
    {
        if (Result is not null)
            return;
        Result = result;
        Completed?.Invoke(this, EventArgs.Empty);
    }

    private readonly Func<NodeAction, IReadOnlyList<INode>, Task> _execute;
    private NodeActionConfirmationResult? _result;
}
