using Cellini.Core.Graph;
using Cellini.UI.Assets;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.UI.Widgets.LocationBar;

/// <summary>
/// One clickable step of the location bar, navigating to <see cref="Path"/>.
/// </summary>
public sealed class BreadcrumbViewModel
{
    public string Label { get; }

    public NodePath Path { get; }

    /// <returns>Whether this is the first crumb, ie. no separator is shown before it</returns>
    public bool IsFirst { get; }

    /// <returns>The icon of the Facet the step switches to, eg. <c>archive</c> for <c>a.zip:archive:</c>; <c>null</c> for steps that switch none</returns>
    public AssetViewModel? Icon { get; }

    public bool HasIcon => Icon is not null;

    public IAsyncRelayCommand NavigateCommand { get; }

    /// <param name="icon">The icon of the Facet the step switches to; <c>null</c> for none</param>
    public BreadcrumbViewModel(string label, NodePath path, bool isFirst, Func<NodePath, Task> navigate, AssetViewModel? icon = null)
    {
        Label = label;
        Path = path;
        IsFirst = isFirst;
        Icon = icon;
        NavigateCommand = new AsyncRelayCommand(() => navigate(path), AsyncRelayCommandOptions.AllowConcurrentExecutions);
    }
}
