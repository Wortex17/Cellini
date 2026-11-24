using CommunityToolkit.Mvvm.Input;

namespace Cellini.GUILib.Widgets.SessionMenu;

/// <summary>
/// One entry of a session list in the <see cref="SessionMenuViewModel"/>: a session, or a separator
/// </summary>
public sealed class SessionMenuItemViewModel
{
    /// <summary>
    /// Header of a separator entry
    /// </summary>
    public const string SeparatorLabel = "-";

    /// <summary>
    /// The session's name, or <see cref="SeparatorLabel"/>
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// Whether the entry stands for the session of the window, shown checked
    /// </summary>
    public bool IsCurrent { get; }

    /// <summary>
    /// <c>null</c> for a separator. Cannot execute for the current session.
    /// </summary>
    public IRelayCommand? Command { get; }

    public SessionMenuItemViewModel(string label, bool isCurrent, Action? execute)
    {
        Label = label;
        IsCurrent = isCurrent;
        Command = execute is null ? null : new RelayCommand(execute, () => !IsCurrent);
    }

    public static SessionMenuItemViewModel CreateSeparator() => new(SeparatorLabel, false, null);
}
