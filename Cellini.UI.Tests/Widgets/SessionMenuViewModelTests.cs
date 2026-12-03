using Cellini.Core.Graph;
using Cellini.Core.Sessions;
using Cellini.UI.Sessions;
using Cellini.UI.Tests.Sessions;
using Cellini.UI.Widgets.SessionMenu;

namespace Cellini.UI.Tests.Widgets;

public sealed class SessionMenuViewModelTests : IDisposable
{
    public void Dispose() => _profile.Dispose();

    [Fact]
    public void Refresh_ListsSessionsWithTheCurrentOneChecked()
    {
        var commands = new RecordingCommands(OpenSession("work"), ["music", "work"]);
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
        var commands = new RecordingCommands(OpenSession("work"), ["music", "work"]);
        var menu = new SessionMenuViewModel(commands);
        menu.Refresh();

        menu.SwitchItems[0].Command!.Execute(null);
        menu.OpenItems[^1].Command!.Execute(null);
        menu.NewWindowCommand.Execute(null);

        Assert.Equal(["switch music", "open :temp", "new window"], commands.Calls);
    }

    // Read-only, so the profile is never written
    private UserSession OpenSession(string name) => _profile.CreateRuntime(isReadOnly: true).Open(name);

    private sealed class RecordingCommands(UserSession session, IReadOnlyList<string> sessionNames) : IWindowSessionCommands
    {
        public UserSession Session => session;

        public List<string> Calls { get; } = [];

        public IReadOnlyList<string> GetSessionNames() => sessionNames;

        public void OpenNewWindow(NavigationHistory? history = null) => Calls.Add(history is null ? "new window" : $"new window at {history.Current}");

        public void SwitchSession(UserSessionSelector selector) => Calls.Add($"switch {selector}");

        public void OpenSession(UserSessionSelector selector) => Calls.Add($"open {selector}");
    }

    private readonly TestProfile _profile = new();
}
