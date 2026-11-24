using System.Windows.Input;
using Cellini.Core.Actions;
using Cellini.Core.Imaging;

namespace Cellini.GUILib.Widgets.NodeActions;

/// <summary>
/// One entry of a node action menu, eg. a context menu: an action, or a disabled hint like "Loading…"
/// </summary>
/// <remarks>Also describes what a button running the default actions shows, see <see cref="NodeActionsViewModel.DefaultActionDisplay"/>.</remarks>
public sealed class NodeActionMenuItemViewModel
{
    public string Label { get; }

    /// <returns>The label without the target's name, eg. <c>Open with</c>; the whole label if there is no target</returns>
    public string LabelBeforeTarget { get; }

    /// <returns>The name the label ends with, eg. <c>VLC media player</c>; <c>null</c> if the action names no target</returns>
    public string? TargetName { get; }

    /// <returns>The icon to show in front of <see cref="TargetName"/>, eg. the application's; <c>null</c> for none</returns>
    public EncodedImage? TargetIcon { get; }

    public bool HasTarget => TargetName is not null;

    public bool HasTargetIcon => TargetIcon is not null;

    /// <returns>Further information, eg. the applications opening the files; shown as tool tip</returns>
    public string? Detail { get; }

    public string? IconName { get; }

    public bool HasIcon => IconName is not null;

    /// <returns>Whether the entry is a default action, ie. one Enter runs; shown highlighted, like the default verb in Explorer</returns>
    public bool IsDefault { get; }

    /// <returns>Runs the action; <c>null</c> for hints</returns>
    public ICommand? Command { get; }

    public bool IsEnabled => Command is not null;

    public NodeActionMenuItemViewModel(string label, string? detail, string? iconName, bool isDefault, ICommand? command, NodeActionTarget? target = null)
    {
        Label = label;
        LabelBeforeTarget = target is not null && label.EndsWith(target.Name, StringComparison.Ordinal) ? label[..^target.Name.Length].TrimEnd() : label;
        TargetName = LabelBeforeTarget == label ? null : target?.Name;
        TargetIcon = TargetName is null ? null : target?.Icon;
        Detail = detail;
        IconName = iconName;
        IsDefault = isDefault;
        Command = command;
    }

    public static NodeActionMenuItemViewModel FromAction(NodeAction action, ICommand? command)
        => new(action.Label, action.Detail, action.IconName, action.IsDefault, command, action.Target);

    public static NodeActionMenuItemViewModel CreateHint(string label) => new(label, null, null, false, null);
}
