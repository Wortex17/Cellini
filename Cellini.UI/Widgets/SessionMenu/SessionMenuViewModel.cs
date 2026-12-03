using System.Collections.ObjectModel;
using Cellini.Core.Sessions;
using Cellini.UI.Sessions;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.UI.Widgets.SessionMenu;

/// <summary>
/// Menu entries of a window for windows and sessions: a new window, and lists of sessions to switch to or to open next to the open ones.
/// </summary>
/// <remarks>The lists are only filled by <see cref="Refresh"/>, eg. when the menu opens, as sessions may be added by other processes.</remarks>
public sealed class SessionMenuViewModel
{
    public const string TemporarySessionLabel = "New temporary session";

    /// <returns>The window's session, eg. shown in the menu</returns>
    public string SessionDisplayName => _commands.Session.DisplayName;

    public IRelayCommand NewWindowCommand { get; }

    /// <summary>
    /// Sessions to switch the window's session to, the current one checked, and a new temporary session
    /// </summary>
    public ObservableCollection<SessionMenuItemViewModel> SwitchItems { get; } = [];

    /// <summary>
    /// Sessions to open next to the open ones, the current one checked, and a new temporary session
    /// </summary>
    public ObservableCollection<SessionMenuItemViewModel> OpenItems { get; } = [];

    public SessionMenuViewModel(IWindowSessionCommands commands)
    {
        _commands = commands;
        NewWindowCommand = new RelayCommand(() => commands.OpenNewWindow());
    }

    /// <summary>
    /// Fills the lists with the sessions that exist now
    /// </summary>
    public void Refresh()
    {
        var names = _commands.GetSessionNames();
        var current = _commands.Session;
        Fill(SwitchItems, names, current, _commands.SwitchSession);
        Fill(OpenItems, names, current, _commands.OpenSession);
    }

    private static void Fill(ObservableCollection<SessionMenuItemViewModel> items, IReadOnlyList<string> names, UserSession current, Action<UserSessionSelector> execute)
    {
        items.Clear();
        foreach (var name in names)
            items.Add(new SessionMenuItemViewModel(name, !current.IsTemporary && name == current.Name, () => execute(UserSessionSelector.Named(name))));
        if (items.Count > 0)
            items.Add(SessionMenuItemViewModel.CreateSeparator());
        items.Add(new SessionMenuItemViewModel(TemporarySessionLabel, false, () => execute(UserSessionSelector.Temporary)));
    }

    private readonly IWindowSessionCommands _commands;
}
