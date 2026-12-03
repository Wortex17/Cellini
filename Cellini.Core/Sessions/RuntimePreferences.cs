using System.IO.Abstractions;
using Cellini.Core.Preferences;
using Cellini.Core.Users;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Sessions;

/// <summary>
/// The preferences a runtime has once: the AppPreferences in <c>app.json</c>, with the AppId. See design/UserPreferences.md, "App".
/// </summary>
/// <remarks>
/// The SessionPreferences and ClientPreferences belong to each <see cref="UserSession"/> the runtime opens, as it may open several.
/// In read-only mode the AppPreferences are read once into memory and never written.
/// </remarks>
public sealed class RuntimePreferences : IDisposable
{
    /// <summary>
    /// The id of the app for this host user, created on the first launch and kept across launches
    /// </summary>
    public static readonly PreferenceKey<Guid?> AppIdKey = new(PreferenceLayer.App, "app.id", null);

    /// <summary>
    /// The session to open without <c>--session</c>: <c>:last</c> or a session name
    /// </summary>
    public static readonly PreferenceKey<string> StartSessionKey = new(PreferenceLayer.App, "sessions.startWith", ":last");

    /// <summary>
    /// The name of the session used last. Temporary sessions never become the last session.
    /// </summary>
    public static readonly PreferenceKey<string?> LastSessionKey = new(PreferenceLayer.App, "sessions.last", null);

    /// <returns>The AppPreferences, aka <c>Preferences.App</c> of the runtime</returns>
    public IPreferenceStore App { get; }

    public Guid AppId { get; }

    public RuntimeSession RuntimeSession { get; }

    public CelliniUser User { get; }

    public RuntimePreferences(CelliniUser user, RuntimeSession runtimeSession, PreferenceLaunchOptions options, IFileSystem fileSystem, IVirtualFileSystem vfs,
        IPreferenceCodec codec, ILogger<PreferenceStore> storeLogger, ILogger<RuntimePreferences> logger)
    {
        User = user;
        RuntimeSession = runtimeSession;
        _app = runtimeSession.IsReadOnly
            ? PreferenceStore.LoadReadOnly(PreferenceLayer.App, null, user.AppPreferencesFilePath, fileSystem, storeLogger, codec, options.Overrides.App)
            : PreferenceStore.Open(PreferenceLayer.App, null, user.AppPreferencesFilePath, fileSystem, vfs, storeLogger, codec, options.Overrides.App);
        App = _app;

        if (App.Get(AppIdKey) is { } appId)
        {
            AppId = appId;
        }
        else
        {
            AppId = Guid.NewGuid();
            App.Set(AppIdKey, AppId);
            logger.LogInformation("Created the AppId {AppId} in {FilePath}", AppId, user.AppPreferencesFilePath);
        }
        logger.LogInformation("Runtime session {RuntimeSessionId} of app {AppId} in {UserFolder}{ReadOnly}", runtimeSession.Id, AppId, user.FolderPath,
            runtimeSession.IsReadOnly ? ", read-only" : "");
    }

    public void Dispose() => _app.Dispose();

    private readonly PreferenceStore _app;
}
