using Cellini.Core.NodeGraphR2;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.GUILib.Widgets.AddressBar;

/// <summary>
/// One clickable step of the address bar, navigating to <see cref="Path"/>.
/// </summary>
public sealed class BreadcrumbViewModel
{
    public string Label { get; }

    public NodePath Path { get; }

    /// <returns>Whether this is the first crumb, ie. no separator is shown before it</returns>
    public bool IsFirst { get; }

    public IAsyncRelayCommand NavigateCommand { get; }

    public BreadcrumbViewModel(string label, NodePath path, bool isFirst, Func<NodePath, Task> navigate)
    {
        Label = label;
        Path = path;
        IsFirst = isFirst;
        NavigateCommand = new AsyncRelayCommand(() => navigate(path), AsyncRelayCommandOptions.AllowConcurrentExecutions);
    }
}
