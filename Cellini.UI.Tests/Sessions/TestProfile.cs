using System.IO.Abstractions;
using Cellini.Core.Preferences;
using Cellini.Core.Sessions;
using Cellini.Core.Users;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.UI.Tests.Sessions;

/// <summary>
/// A profile of the Cellini user in a temporary folder on disk, as session locks rely on real file sharing. Deleted on dispose.
/// </summary>
internal sealed class TestProfile : IDisposable
{
    public CelliniUser User { get; } = new(Path.Combine(Path.GetTempPath(), "cellini-ui-tests-profile-" + Guid.NewGuid().ToString("N")));

    /// <returns>A new runtime on the profile; several stand for several processes. Disposed with the profile.</returns>
    public TestRuntime CreateRuntime(bool isReadOnly = false)
    {
        var options = PreferenceLaunchOptions.None with { IsReadOnly = isReadOnly };
        var fileSystem = new FileSystem();
        var vfs = new VirtualFileSystem(fileSystem, NullLogger<VirtualFileSystem>.Instance);
        var preferences = new RuntimePreferences(User, RuntimeSession.Create(isReadOnly), options, fileSystem, vfs, PlainJsonPreferenceCodec.Instance,
            NullLogger<PreferenceStore>.Instance, NullLogger<RuntimePreferences>.Instance);
        var catalog = new UserSessionCatalog(preferences, options, fileSystem, vfs, PlainJsonPreferenceCodec.Instance, NullLoggerFactory.Instance);
        var runtime = new TestRuntime(preferences, catalog, vfs);
        _runtimes.Add(runtime);
        return runtime;
    }

    public void Dispose()
    {
        foreach (var runtime in _runtimes)
            runtime.Dispose();
        if (Directory.Exists(User.FolderPath))
            Directory.Delete(User.FolderPath, recursive: true);
    }

    private readonly List<TestRuntime> _runtimes = [];
}

internal sealed record TestRuntime(RuntimePreferences Preferences, UserSessionCatalog Catalog, VirtualFileSystem Vfs) : IDisposable
{
    public UserSession Open(string selector)
    {
        Assert.True(UserSessionSelector.TryParse(selector, out var parsed, out var parseError), parseError);
        Assert.True(Catalog.TryOpen(parsed, out var session, out var error), error);
        return session;
    }

    public void Dispose()
    {
        Catalog.Dispose();
        Preferences.Dispose();
        Vfs.Dispose();
    }
}
