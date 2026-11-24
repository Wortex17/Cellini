using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.GUILib.Preferences;

/// <summary>
/// <see cref="IUserPreferences"/> kept in memory and, if a file is given, saved to it as a JSON object on every change.
/// </summary>
/// <remarks>
/// Used for every preference level, eg. the app preferences of the Cellini user, a session's or a window's, each with its own file.
/// The file may be shared by several processes, eg. the GUI and the CLI. Every save locks the file, reads it again,
/// applies only the keys this instance changed since its last save and writes the result. Values other processes saved meanwhile are taken over,
/// and <see cref="Changed"/> is raised for them.
/// A missing file starts empty. A file that cannot be read also starts empty, and is overwritten by the next change.
/// Failing to save is logged as warning and does not throw, as losing a setting should not break the GUI.
/// Changes that could not be saved are tried again with the next change.
/// </remarks>
public sealed class UserPreferences : IUserPreferences
{
    /// <summary>
    /// The file the preferences are saved to. <c>null</c> if they are kept in memory only.
    /// </summary>
    public string? FilePath { get; }

    public event EventHandler<UserPreferencesChangedEventArgs>? Changed;

    /// <param name="filePath">File to load from and save to; <c>null</c> to keep the preferences in memory only, eg. for tests</param>
    /// <param name="logger"><c>null</c> to log nothing, eg. for tests</param>
    public UserPreferences(string? filePath = null, ILogger<UserPreferences>? logger = null)
    {
        FilePath = filePath;
        _logger = logger ?? NullLogger<UserPreferences>.Instance;
        _values = LoadValues(filePath, _logger);
    }

    public IReadOnlyList<string> GetKeys()
    {
        lock (_lock)
            return _values.Select(property => property.Key).ToList();
    }

    public bool TryGetValue<T>(string key, [MaybeNullWhen(false)] out T value)
    {
        JsonNode? node;
        lock (_lock)
        {
            if (!_values.TryGetPropertyValue(key, out node))
            {
                value = default;
                return false;
            }
            node = node?.DeepClone();
        }

        try
        {
            value = node.Deserialize<T>(SerializerOptions);
            return value is not null;
        }
        catch (JsonException)
        {
            // Eg. edited by hand, or written by another version
            value = default;
            return false;
        }
    }

    public void SetValue<T>(string key, T value)
    {
        var node = JsonSerializer.SerializeToNode(value, SerializerOptions);
        List<string> foreignKeys;
        lock (_lock)
        {
            if (_values.TryGetPropertyValue(key, out var existingNode) && JsonNode.DeepEquals(existingNode, node))
                return;
            _values[key] = node;
            _pendingChanges[key] = new PendingChange(node, IsRemoved: false);
            foreignKeys = SaveValues();
        }
        RaiseChanged(foreignKeys, key);
    }

    public bool RemoveValue(string key)
    {
        List<string> foreignKeys;
        lock (_lock)
        {
            if (!_values.Remove(key))
                return false;
            _pendingChanges[key] = new PendingChange(null, IsRemoved: true);
            foreignKeys = SaveValues();
        }
        RaiseChanged(foreignKeys, key);
        return true;
    }

    public void Clear()
    {
        lock (_lock)
        {
            _logger.LogInformation("Clearing the user preferences in {FilePath}", FilePath);
            _values.Clear();
            _pendingChanges.Clear();
            _isClearPending = true;
            SaveValues();
        }
        Changed?.Invoke(this, new UserPreferencesChangedEventArgs(null));
    }

    /// <summary>
    /// Deletes the file. The values stay in memory, but are not saved anymore, eg. for a window that was closed and is forgotten.
    /// </summary>
    public void DeleteFile()
    {
        lock (_lock)
        {
            _isFileDeleted = true;
            _pendingChanges.Clear();
            if (FilePath is null)
                return;
            try
            {
                File.Delete(FilePath);
                _logger.LogDebug("Deleted the user preferences file {FilePath}", FilePath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("Could not delete the user preferences file {FilePath}: {ErrorMessage}", FilePath, exception.Message);
            }
        }
    }

    /// <summary>
    /// Opens <paramref name="filePath"/> exclusively, so no other process reads or writes it meanwhile.
    /// Waits a moment if another process holds it.
    /// </summary>
    /// <exception cref="IOException">When the file stays locked by another process</exception>
    private static FileStream OpenLocked(string filePath, FileMode mode)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return new FileStream(filePath, mode, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException exception) when (attempt < LockAttempts && exception is not FileNotFoundException and not DirectoryNotFoundException)
            {
                // Locked by another process saving its changes
                Thread.Sleep(LockRetryDelay);
            }
        }
    }

    /// <returns>The JSON object in <paramref name="stream"/>; <c>null</c> if it is not one, eg. empty or broken</returns>
    private static JsonObject? ReadValues(FileStream stream)
    {
        stream.Position = 0;
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var text = reader.ReadToEnd();
        if (text.Length == 0)
            return null;
        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonObject LoadValues(string? filePath, ILogger logger)
    {
        if (filePath is null)
            return [];
        if (!File.Exists(filePath))
        {
            logger.LogDebug("No user preferences in {FilePath} yet, starting with defaults", filePath);
            return [];
        }
        try
        {
            using var stream = OpenLocked(filePath, FileMode.Open);
            var values = ReadValues(stream);
            if (values is null)
                logger.LogWarning("Could not read the user preferences from {FilePath}, starting with defaults", filePath);
            else
                logger.LogDebug("Loaded {KeyCount} user preferences from {FilePath}", values.Count, filePath);
            return values ?? [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Could not read the user preferences from {FilePath}, starting with defaults: {ErrorMessage}", filePath, exception.Message);
            return [];
        }
    }

    /// <summary>
    /// Merges the pending changes into the file and takes over what other processes saved meanwhile.
    /// Called under <see cref="_lock"/>.
    /// </summary>
    /// <returns>Keys whose values were changed by other processes</returns>
    private List<string> SaveValues()
    {
        if (FilePath is null || _isFileDeleted)
        {
            _pendingChanges.Clear();
            _isClearPending = false;
            return [];
        }

        JsonObject mergedValues;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            using var stream = OpenLocked(FilePath, FileMode.OpenOrCreate);
            // A broken file is replaced by what this instance knows
            mergedValues = _isClearPending ? [] : ReadValues(stream) ?? (JsonObject)_values.DeepClone();
            foreach (var (key, change) in _pendingChanges)
            {
                if (change.IsRemoved)
                    mergedValues.Remove(key);
                else
                    mergedValues[key] = change.Node?.DeepClone();
            }

            var bytes = Encoding.UTF8.GetBytes(mergedValues.ToJsonString(SerializerOptions));
            stream.Position = 0;
            stream.SetLength(0);
            stream.Write(bytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Could not save the user preferences to {FilePath}, trying again with the next change: {ErrorMessage}", FilePath, exception.Message);
            return [];
        }
        _logger.LogTrace("Saved {ChangeCount} changed user preferences to {FilePath}", _pendingChanges.Count, FilePath);

        _pendingChanges.Clear();
        _isClearPending = false;
        var foreignKeys = _values.Select(property => property.Key)
            .Concat(mergedValues.Select(property => property.Key))
            .Distinct()
            .Where(key => !JsonNode.DeepEquals(_values[key], mergedValues[key]) || _values.ContainsKey(key) != mergedValues.ContainsKey(key))
            .ToList();
        _values = mergedValues;
        if (foreignKeys.Count > 0)
            _logger.LogDebug("Took over {KeyCount} user preferences other processes saved to {FilePath}: {Keys}", foreignKeys.Count, FilePath, foreignKeys);
        return foreignKeys;
    }

    private void RaiseChanged(List<string> foreignKeys, string key)
    {
        foreach (var foreignKey in foreignKeys)
            Changed?.Invoke(this, new UserPreferencesChangedEventArgs(foreignKey));
        Changed?.Invoke(this, new UserPreferencesChangedEventArgs(key));
    }

    private const int LockAttempts = 20;

    private static readonly TimeSpan LockRetryDelay = TimeSpan.FromMilliseconds(50);

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly ILogger<UserPreferences> _logger;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, PendingChange> _pendingChanges = [];
    private JsonObject _values;
    private bool _isClearPending;
    private bool _isFileDeleted;

    /// <param name="Node">The new value; unused if <paramref name="IsRemoved"/></param>
    private readonly record struct PendingChange(JsonNode? Node, bool IsRemoved);
}
