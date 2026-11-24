using Cellini.GUILib.Sessions;
using Cellini.GUILib.Users;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.GUILib.Tests.Sessions;

public sealed class SessionWindowsTests : IDisposable
{
    public void Dispose()
    {
        _directory.Delete(recursive: true);
    }

    [Fact]
    public void TryOpen_FailsWhileAnotherProcessHostsTheSession()
    {
        var session = _catalog.Open("work");
        // Another catalog stands for another process
        var sameSessionElsewhere = new SessionCatalog(_user, NullLoggerFactory.Instance).Open("work");
        Assert.True(SessionWindows.TryOpen(session, NullLogger<SessionWindows>.Instance, out var windows, out _));

        Assert.False(SessionWindows.TryOpen(sameSessionElsewhere, NullLogger<SessionWindows>.Instance, out _, out var error));
        Assert.Contains("work", error);

        windows.Close();
        Assert.True(SessionWindows.TryOpen(sameSessionElsewhere, NullLogger<SessionWindows>.Instance, out var reopened, out _));
        reopened.Close();
    }

    [Fact]
    public void RemoveClosedWindow_ForgetsAllButTheLastWindow()
    {
        var session = _catalog.Open("work");
        Assert.True(SessionWindows.TryOpen(session, NullLogger<SessionWindows>.Instance, out var windows, out _));
        var first = AddStoredWindow(windows);
        var last = AddStoredWindow(windows);

        Assert.False(windows.RemoveClosedWindow(first));
        Assert.True(windows.RemoveClosedWindow(last));

        Assert.False(windows.IsOpen);
        Assert.Equal([last.Id], session.GetStoredClientIds(SessionClientKind.Window));
    }

    [Fact]
    public void Close_KeepsAllOpenWindowsForTheNextStart()
    {
        var session = _catalog.Open("work");
        Assert.True(SessionWindows.TryOpen(session, NullLogger<SessionWindows>.Instance, out var windows, out _));
        var ids = new[] { AddStoredWindow(windows).Id, AddStoredWindow(windows).Id };

        windows.Close();

        Assert.True(SessionWindows.TryOpen(session, NullLogger<SessionWindows>.Instance, out var reopened, out _));
        var restored = reopened.RestoreStoredWindows();
        Assert.Equal(ids.Order(), restored.Select(window => window.Id).Order());
        Assert.True(restored[0].Preferences.TryGetValue<int>("a", out _));
        reopened.Close();
    }

    [Fact]
    public void ForgetStoredWindows_KeepsOpenWindows()
    {
        var session = _catalog.Open("work");
        Assert.True(SessionWindows.TryOpen(session, NullLogger<SessionWindows>.Instance, out var windows, out _));
        AddStoredWindow(windows);
        windows.Close();

        Assert.True(SessionWindows.TryOpen(session, NullLogger<SessionWindows>.Instance, out var reopened, out _));
        var replacement = AddStoredWindow(reopened);
        reopened.ForgetStoredWindows();

        Assert.Equal([replacement.Id], session.GetStoredClientIds(SessionClientKind.Window));
        reopened.Close();
    }

    [Fact]
    public void Close_DeletesTemporarySession()
    {
        var session = _catalog.CreateTemporary();
        Assert.True(SessionWindows.TryOpen(session, NullLogger<SessionWindows>.Instance, out var windows, out _));
        var window = AddStoredWindow(windows);
        session.Preferences.SetValue("b", 2);

        windows.Close();
        // Late saves, eg. of a closing window, do not bring it back
        window.Preferences.SetValue("c", 3);

        Assert.False(Directory.Exists(session.FolderPath));
        Assert.Throws<InvalidOperationException>(() => windows.AddNewWindow());
    }

    private static SessionWindow AddStoredWindow(SessionWindows windows)
    {
        var window = windows.AddNewWindow();
        window.Preferences.SetValue("a", 1);
        return window;
    }

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("cellini-session-windows-");
    private CelliniUser _user => new(Path.Combine(_directory.FullName, "Cellini"));
    private SessionCatalog _catalog => _catalogInstance ??= new SessionCatalog(_user, NullLoggerFactory.Instance);
    private SessionCatalog? _catalogInstance;
}
