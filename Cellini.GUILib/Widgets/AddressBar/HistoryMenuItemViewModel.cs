using Cellini.Core.NodeGraphR2;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.GUILib.Widgets.AddressBar;

/// <summary>
/// One entry of the back or forward history menu of the address bar
/// </summary>
public sealed class HistoryMenuItemViewModel
{
    /// <returns>The display name of the entry's node, eg. 'Local Disk (C:)', or its last path segment</returns>
    public string Label { get; }

    public NodePath Path { get; }

    /// <returns>The full path, eg. as tool tip, as labels of different entries may be alike</returns>
    public string PathText => Path.ToString();

    /// <summary>
    /// Goes back or forward to the entry, ie. the skipped entries stay in the history
    /// </summary>
    public IAsyncRelayCommand NavigateCommand { get; }

    /// <summary>
    /// Opens a new window at the entry, with a copy of the history moved to it. Cannot execute if the client hosts no windows.
    /// </summary>
    public IRelayCommand OpenInNewWindowCommand { get; }

    public HistoryMenuItemViewModel(string label, NodePath path, Func<Task> navigate, Action? openInNewWindow)
    {
        Label = label;
        Path = path;
        NavigateCommand = new AsyncRelayCommand(navigate, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        OpenInNewWindowCommand = new RelayCommand(() => openInNewWindow?.Invoke(), () => openInNewWindow is not null);
    }
}
