using System.Windows.Input;

namespace Cellini.GUILib.Widgets.NodeActions;

/// <summary>
/// One entry of a node action menu, eg. a context menu: an action, or a disabled hint like "Loading…"
/// </summary>
public sealed class NodeActionMenuItemViewModel
{
    public string Label { get; }

    /// <returns>Further information, eg. the applications opening the files; shown as tool tip</returns>
    public string? Detail { get; }

    public string? IconName { get; }

    public bool HasIcon => IconName is not null;

    /// <returns>Whether the entry is a default action, ie. one Enter runs; shown highlighted, like the default verb in Explorer</returns>
    public bool IsDefault { get; }

    /// <returns>Runs the action; <c>null</c> for hints</returns>
    public ICommand? Command { get; }

    public bool IsEnabled => Command is not null;

    public NodeActionMenuItemViewModel(string label, string? detail, string? iconName, bool isDefault, ICommand? command)
    {
        Label = label;
        Detail = detail;
        IconName = iconName;
        IsDefault = isDefault;
        Command = command;
    }

    public static NodeActionMenuItemViewModel CreateHint(string label) => new(label, null, null, false, null);
}
