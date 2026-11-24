using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Cellini.GUILib.Preferences;

/// <summary>
/// <see cref="IUserPreferences"/> kept in memory and, if a file is given, saved to it as a JSON object on every change.
/// </summary>
/// <remarks>
/// A missing file starts empty. A file that cannot be read also starts empty, and is overwritten by the next change.
/// Failing to save is logged to <see cref="Trace"/> and does not throw, as losing a setting should not break the GUI.
/// </remarks>
public sealed class UserPreferences : IUserPreferences
{
    /// <summary>
    /// The per-user preferences file, ie. <c>%APPDATA%\Cellini\preferences.json</c> on Windows and <c>~/.config/Cellini/preferences.json</c> on Linux
    /// </summary>
    public static string DefaultFilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cellini", "preferences.json");

    /// <summary>
    /// The file the preferences are saved to. <c>null</c> if they are kept in memory only.
    /// </summary>
    public string? FilePath { get; }

    public event EventHandler<UserPreferencesChangedEventArgs>? Changed;

    /// <param name="filePath">File to load from and save to; <c>null</c> to keep the preferences in memory only, eg. for tests</param>
    public UserPreferences(string? filePath = null)
    {
        FilePath = filePath;
        _values = LoadValues(filePath);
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
        lock (_lock)
        {
            if (_values.TryGetPropertyValue(key, out var existingNode) && JsonNode.DeepEquals(existingNode, node))
                return;
            _values[key] = node;
            SaveValues();
        }
        Changed?.Invoke(this, new UserPreferencesChangedEventArgs(key));
    }

    public bool RemoveValue(string key)
    {
        lock (_lock)
        {
            if (!_values.Remove(key))
                return false;
            SaveValues();
        }
        Changed?.Invoke(this, new UserPreferencesChangedEventArgs(key));
        return true;
    }

    public void Clear()
    {
        lock (_lock)
        {
            _values.Clear();
            SaveValues();
        }
        Changed?.Invoke(this, new UserPreferencesChangedEventArgs(null));
    }

    private static JsonObject LoadValues(string? filePath)
    {
        if (filePath is null || !File.Exists(filePath))
            return [];
        try
        {
            return JsonNode.Parse(File.ReadAllText(filePath)) as JsonObject ?? [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Trace.TraceWarning($"Could not read the user preferences from '{filePath}', starting with defaults: {exception.Message}");
            return [];
        }
    }

    /// <summary>
    /// Called under <see cref="_lock"/>
    /// </summary>
    private void SaveValues()
    {
        if (FilePath is null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, _values.ToJsonString(SerializerOptions));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Could not save the user preferences to '{FilePath}': {exception.Message}");
        }
    }

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly Lock _lock = new();
    private readonly JsonObject _values;
}
