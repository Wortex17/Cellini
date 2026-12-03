using Cellini.Core.Sessions;
using Cellini.UI.Sessions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.UI.Tests.Sessions;

public sealed class SessionWindowsTests : IDisposable
{
    [Fact]
    public void TryOpen_FailsWhileAnotherRuntimeHostsTheSession_AndClosesItsSession()
    {
        var windows = OpenWindows(_profile.CreateRuntime(), "work");
        // Another runtime stands for another process
        var other = _profile.CreateRuntime();
        var sameSessionElsewhere = other.Open("work");

        Assert.False(SessionWindows.TryOpen(sameSessionElsewhere, ClientKind, null, NullLogger<SessionWindows>.Instance, out _, out var error));
        Assert.Contains("work", error);
        Assert.True(sameSessionElsewhere.IsDisposed);

        windows.Close();
        OpenWindows(other, "work").Close();
    }

    [Fact]
    public void RemoveClosedWindow_ForgetsAllButTheLastWindow()
    {
        var runtime = _profile.CreateRuntime();
        var windows = OpenWindows(runtime, "work");
        var first = AddStoredWindow(windows);
        var last = AddStoredWindow(windows);

        Assert.False(windows.RemoveClosedWindow(first));
        Assert.True(windows.RemoveClosedWindow(last));

        Assert.False(windows.IsOpen);
        Assert.True(windows.Session.IsDisposed);
        var reopened = OpenWindows(runtime, "work");
        Assert.Equal([last.Id], reopened.RestoreStoredWindows().Select(window => window.Id));
        reopened.Close();
    }

    [Fact]
    public void Close_KeepsAllOpenWindowsForTheNextStart()
    {
        var windows = OpenWindows(_profile.CreateRuntime(), "work");
        var ids = new[] { AddStoredWindow(windows).Id, AddStoredWindow(windows).Id };
        windows.ClientPreferences.SetValue(UI.Windowing.WindowPlacementStore.LastPlacementKey, 1);

        windows.Close();

        var reopened = OpenWindows(_profile.CreateRuntime(), "work");
        var restored = reopened.RestoreStoredWindows();
        Assert.Equal(ids.Order(), restored.Select(window => window.Id).Order());
        Assert.True(restored[0].Preferences.TryGetValue<int>("a", out _));
        Assert.Contains($"window.{ids[0]}.a", reopened.ClientPreferences.GetKeys());
        reopened.Close();
    }

    [Fact]
    public void ForgetStoredWindows_KeepsOpenWindows()
    {
        var runtime = _profile.CreateRuntime();
        var windows = OpenWindows(runtime, "work");
        AddStoredWindow(windows);
        windows.Close();

        var reopened = OpenWindows(runtime, "work");
        var replacement = AddStoredWindow(reopened);
        reopened.ForgetStoredWindows();
        reopened.Close();

        var again = OpenWindows(runtime, "work");
        Assert.Equal([replacement.Id], again.RestoreStoredWindows().Select(window => window.Id));
        again.Close();
    }

    [Fact]
    public void Close_LeavesATemporarySessionToTheCleanupOfALaterLaunch()
    {
        var windows = OpenWindows(_profile.CreateRuntime(), ":temp");
        AddStoredWindow(windows);
        var folderPath = windows.Session.FolderPath!;

        windows.Close();

        Assert.True(windows.Session.IsDisposed);
        Assert.Throws<InvalidOperationException>(() => windows.AddNewWindow());
        Assert.Equal(1, _profile.CreateRuntime().Catalog.CleanUpTemporarySessions());
        Assert.False(Directory.Exists(folderPath));
    }

    public void Dispose() => _profile.Dispose();

    private const string ClientKind = "testgui";

    private static SessionWindows OpenWindows(TestRuntime runtime, string selector)
    {
        Assert.True(SessionWindows.TryOpen(runtime.Open(selector), ClientKind, null, NullLogger<SessionWindows>.Instance, out var windows, out var error), error);
        return windows;
    }

    private static SessionWindow AddStoredWindow(SessionWindows windows)
    {
        var window = windows.AddNewWindow();
        window.Preferences.SetValue("a", 1);
        return window;
    }

    private readonly TestProfile _profile = new();
}
