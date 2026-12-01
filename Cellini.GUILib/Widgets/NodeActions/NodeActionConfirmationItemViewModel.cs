using Cellini.Core.NodeGraphR2;
using Cellini.Core.NodeGraphR2.FileSystem;
using Cellini.GUILib.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.GUILib.Widgets.NodeActions;

/// <summary>
/// One node of a <see cref="NodeActionConfirmationViewModel"/>, eg. a folder to open in a new window
/// </summary>
public sealed class NodeActionConfirmationItemViewModel : ObservableObject
{
    public INode Node { get; }

    public string Name => NodeLabels.GetDataDisplayName(Node);

    /// <returns>The native path if there is one, eg. <c>C:\Users\me</c>, otherwise the node path</returns>
    public string PathText => FsNodes.GetNativePath(Node) ?? Node.Path.ToString();

    public bool IsContainer => FsNodes.IsContainer(Node);

    /// <returns>Whether the action ran on this node alone already, so accepting leaves it out</returns>
    public bool IsDone
    {
        get => _isDone;
        internal set
        {
            if (SetProperty(ref _isDone, value))
                OnPropertyChanged(nameof(Opacity));
        }
    }

    /// <returns>Done items are faded, but can be run again</returns>
    public double Opacity => IsDone ? 0.45 : 1.0;

    /// <summary>
    /// Runs the action on this node alone, also if it is done already
    /// </summary>
    public IAsyncRelayCommand RunCommand { get; }

    public NodeActionConfirmationItemViewModel(INode node, Func<Task> run)
    {
        Node = node;
        RunCommand = new AsyncRelayCommand(run, AsyncRelayCommandOptions.AllowConcurrentExecutions);
    }

    private bool _isDone;
}
