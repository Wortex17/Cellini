using Cellini.Core.NodeGraphR2;
using Cellini.GUILib.Sessions;
using Cellini.GUILib.Users;
using Cellini.GUILib.Widgets.SessionMenu;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.GUILib.Tests.Widgets;

public sealed class SessionMenuViewModelTests : IDisposable
{
    public void Dispose()
    {
        _directory.Delete(recursive: true);
    }

    [Fact]
    public void Refresh_ListsSessionsWithTheCurrentOneChecked()
    {
        var commands = new RecordingCommands(_catalog.Open("work"), ["music", "work"]);
        var menu = new SessionMenuViewModel(commands);

        menu.Refresh();

        Assert.Equal(["music", "work", SessionMenuItemViewModel.SeparatorLabel, SessionMenuViewModel.TemporarySessionLabel], menu.SwitchItems.Select(item => item.Label));
        Assert.Equal([false, true, false, false], menu.SwitchItems.Select(item => item.IsCurrent));
        Assert.Null(menu.SwitchItems[2].Command);
        Assert.False(menu.SwitchItems[1].Command!.CanExecute(null));
        Assert.Equal(menu.SwitchItems.Select(item => item.Label), menu.OpenItems.Select(item => item.Label));
    }

    [Fact]
    public void Commands_PassTheChosenSession()
    {
        var commands = new RecordingCommands(_catalog.Open("work"), ["music", "work"]);
        var menu = new SessionMenuViewModel(commands);
        menu.Refresh();

        menu.SwitchItems[0].Command!.Execute(null);
        menu.OpenItems[^1].Command!.Execute(null);
        menu.NewWindowCommand.Execute(null);

        Assert.Equal(["switch music", "open :temp", "new window"], commands.Calls);
    }

    private sealed class RecordingCommands(Session session, IReadOnlyList<string> sessionNames) : IWindowSessionCommands
    {
        public Session Session => session;

        public List<string> Calls { get; } = [];

        public IReadOnlyList<string> GetSessionNames() => sessionNames;

        public void OpenNewWindow(NavigationHistory? history = null) => Calls.Add(history is null ? "new window" : $"new window at {history.Current}");

        public void SwitchSession(SessionSelector selector) => Calls.Add($"switch {selector}");

        public void OpenSession(SessionSelector selector) => Calls.Add($"open {selector}");
    }

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("cellini-session-menu-");
    private SessionCatalog _catalog => new(new CelliniUser(_directory.FullName), NullLoggerFactory.Instance);
}
