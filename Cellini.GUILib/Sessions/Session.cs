using System.Diagnostics.CodeAnalysis;
using Cellini.GUILib.Preferences;
using Microsoft.Extensions.Logging;

namespace Cellini.GUILib.Sessions;

/// <summary>
/// A named set of clients (windows, terminals) and the preferences they share. Kept in its own folder, see docs/SessionsDesign.md.
/// </summary>
/// <remarks>
/// Get sessions from an <see cref="ISessionCatalog"/>, which hands out one instance per session.
/// The session itself does not decide when clients are stored or forgotten; for windows see <see cref="SessionWindows"/>.
/// </remarks>
public sealed class Session
{
    /// <summary>
    /// The session's name, ie. its folder name. For a temporary session a generated name starting with <see cref="SessionNames.ReservedPrefix"/>.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Whether the session is deleted once it closes, see <see cref="SessionSelector.Temporary"/>
    /// </summary>
    public bool IsTemporary { get; }

    public string FolderPath { get; }

    /// <summary>
    /// Name to show to the user, eg. in a window title
    /// </summary>
    public string DisplayName => IsTemporary ? "Temporary session" : Name;

    /// <summary>
    /// Preferences shared by all clients of the session, eg. column layouts. Kept in <c>session.json</c>.
    /// </summary>
    public UserPreferences Preferences { get; }

    internal Session(string name, string folderPath, bool isTemporary, ILoggerFactory loggerFactory)
    {
        Name = name;
        FolderPath = folderPath;
        IsTemporary = isTemporary;
        _logger = loggerFactory.CreateLogger<Session>();
        _preferencesLogger = loggerFactory.CreateLogger<UserPreferences>();
        Preferences = new UserPreferences(Path.Combine(folderPath, "session.json"), _preferencesLogger);
    }

    /// <returns>The ids of the clients of <paramref name="kind"/> that have stored preferences, in no particular order</returns>
    public IReadOnlyList<string> GetStoredClientIds(SessionClientKind kind)
    {
        var folderPath = GetClientFolderPath(kind);
        if (!Directory.Exists(folderPath))
            return [];
        return Directory.GetFiles(folderPath, "*" + ClientFileExtension)
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .ToList();
    }

    /// <returns>
    /// The preferences of a client, eg. a window's placement. Kept in a file of its own, so they may be opened for a new client before anything is stored.
    /// </returns>
    /// <exception cref="ArgumentException">When <paramref name="clientId"/> cannot be a file name, eg. contains a path separator</exception>
    public UserPreferences OpenClientPreferences(SessionClientKind kind, string clientId)
    {
        if (clientId.Length == 0 || clientId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || clientId.Contains('/') || clientId.Contains('\\'))
            throw new ArgumentException($"The client id '{clientId}' must be a valid file name. Use {nameof(CreateClientId)} for new clients.", nameof(clientId));
        return new UserPreferences(Path.Combine(GetClientFolderPath(kind), clientId + ClientFileExtension), _preferencesLogger);
    }

    /// <returns>A new, unique client id</returns>
    public static string CreateClientId() => Guid.NewGuid().ToString("N");

    /// <summary>
    /// Locks the session's windows for this process, so no other GUI process hosts them at the same time.
    /// Keep the lock while the session's windows are open and dispose it once they closed.
    /// </summary>
    /// <returns><c>false</c> if another process holds the lock</returns>
    public bool TryLockWindows([NotNullWhen(true)] out IDisposable? windowsLock)
    {
        windowsLock = TryOpenLockFile(Path.Combine(FolderPath, WindowsLockFileName));
        if (windowsLock is null)
            _logger.LogDebug("The windows of session {SessionName} are locked by another process", Name);
        else
            _logger.LogDebug("Locked the windows of session {SessionName}", Name);
        return windowsLock is not null;
    }

    /// <summary>
    /// Deletes the session's folder with all its files
    /// </summary>
    /// <remarks>Stops saving the session preferences. Client preferences still open should be deleted by their owners first.</remarks>
    internal void DeleteFolder()
    {
        Preferences.DeleteFile();
        try
        {
            if (Directory.Exists(FolderPath))
                Directory.Delete(FolderPath, recursive: true);
            _logger.LogInformation("Deleted the folder of session {SessionName}: {FolderPath}", Name, FolderPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Could not delete the folder of session {SessionName} at {FolderPath}: {ErrorMessage}", Name, FolderPath, exception.Message);
        }
    }

    /// <returns>The opened lock file; <c>null</c> if another process holds it</returns>
    internal static FileStream? TryOpenLockFile(string filePath)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            // Also an advisory lock on Linux, which .NET takes for FileShare.None
            return new FileStream(filePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException)
        {
            return null;
        }
    }

    internal const string WindowsLockFileName = "windows.lock";

    private const string ClientFileExtension = ".json";

    private readonly ILogger<Session> _logger;
    private readonly ILogger<UserPreferences> _preferencesLogger;

    private string GetClientFolderPath(SessionClientKind kind) => Path.Combine(FolderPath, kind switch
    {
        SessionClientKind.Window => "windows",
        SessionClientKind.Terminal => "terminals",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    });
}
