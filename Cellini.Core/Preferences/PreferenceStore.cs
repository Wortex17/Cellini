using System.IO.Abstractions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cellini.Core.VFS;
using Cellini.Core.VFS.Watching;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Preferences;

/// <summary>
/// <see cref="IPreferenceStore"/> over one file, or in memory only.
/// </summary>
/// <remarks>
/// Saving locks the file through a lock file next to it (<c>&lt;file&gt;.lock</c>), as the file itself is replaced: the merged values are written
/// to a temporary file, which is renamed over the old one, so a crash never leaves half a file.
/// A store that follows its file does so through a VFS file subscription. It recognises its own writes by their bytes and ignores them.
/// A broken file is logged and read as empty; the next save replaces it with what this store knows.
/// </remarks>
public sealed class PreferenceStore : IPreferenceStore, IDisposable
{
    public PreferenceLayer Layer { get; }

    public string? ClientKind { get; }

    public string? FilePath { get; }

    public bool IsReadOnly { get; }

    public event EventHandler<PreferenceChangedEventArgs>? Changed;

    private PreferenceStore(PreferenceLayer layer, string? clientKind, string? filePath, bool isReadOnly, IFileSystem? fileSystem, IPreferenceCodec codec,
        IReadOnlyDictionary<string, string>? overrides, ILogger<PreferenceStore> logger)
    {
        if ((layer == PreferenceLayer.Client) != (clientKind is not null))
            throw new ArgumentException($"A store of the {layer} layer {(clientKind is null ? "needs" : "takes no")} client kind.", nameof(clientKind));
        Layer = layer;
        ClientKind = clientKind;
        FilePath = filePath;
        IsReadOnly = isReadOnly;
        _fileSystem = fileSystem;
        _codec = codec;
        _logger = logger;
        foreach (var (path, text) in overrides ?? new Dictionary<string, string>())
            _overrides[path] = text;
        _unclaimedOverridePaths.UnionWith(_overrides.Keys);
    }

    /// <summary>
    /// Opens the store of the file at <paramref name="filePath"/>: reads it, persists every change, and, given a VFS, follows changes of other runtimes.
    /// </summary>
    /// <param name="clientKind">The client kind of a <see cref="PreferenceLayer.Client"/> store; <c>null</c> for the other layers.</param>
    /// <param name="vfs">Follows the file to see the changes of other runtimes; <c>null</c> to not follow it.</param>
    /// <param name="codec">How the file is encoded; <see cref="PlainJsonPreferenceCodec"/> if <c>null</c>.</param>
    /// <param name="overrides">Values given on the command line, by path, as text; JSON for anything but strings.</param>
    /// <exception cref="ArgumentException">When <paramref name="clientKind"/> does not fit <paramref name="layer"/>.</exception>
    public static PreferenceStore Open(PreferenceLayer layer, string? clientKind, string filePath, IFileSystem fileSystem, IVirtualFileSystem? vfs, ILogger<PreferenceStore> logger,
        IPreferenceCodec? codec = null, IReadOnlyDictionary<string, string>? overrides = null)
    {
        var store = new PreferenceStore(layer, clientKind, filePath, isReadOnly: false, fileSystem, codec ?? PlainJsonPreferenceCodec.Instance, overrides, logger);
        store._values = store.ReadFileOrEmpty() ?? [];
        logger.LogDebug("Opened the {Layer} preferences {FilePath} with {PathCount} values", layer, filePath, store._values.Count);
        if (vfs is not null)
            store.Follow(vfs);
        return store;
    }

    /// <summary>
    /// Reads the file at <paramref name="filePath"/> once into memory, if it exists, and never writes it, eg. for the read-only mode.
    /// </summary>
    /// <remarks>Takes no lock and does not follow the file, so it may read a file another runtime has open.</remarks>
    /// <exception cref="ArgumentException">When <paramref name="clientKind"/> does not fit <paramref name="layer"/>.</exception>
    public static PreferenceStore LoadReadOnly(PreferenceLayer layer, string? clientKind, string filePath, IFileSystem fileSystem, ILogger<PreferenceStore> logger,
        IPreferenceCodec? codec = null, IReadOnlyDictionary<string, string>? overrides = null)
    {
        var store = new PreferenceStore(layer, clientKind, filePath, isReadOnly: true, fileSystem, codec ?? PlainJsonPreferenceCodec.Instance, overrides, logger);
        store._values = store.ReadFileOrEmpty() ?? [];
        logger.LogDebug("Loaded the {Layer} preferences {FilePath} read-only with {PathCount} values", layer, filePath, store._values.Count);
        return store;
    }

    /// <summary>
    /// Creates an empty store in memory only, eg. for a temporary session in read-only mode or for tests.
    /// </summary>
    /// <exception cref="ArgumentException">When <paramref name="clientKind"/> does not fit <paramref name="layer"/>.</exception>
    public static PreferenceStore CreateInMemory(PreferenceLayer layer, string? clientKind, ILogger<PreferenceStore> logger, IReadOnlyDictionary<string, string>? overrides = null)
    {
        return new PreferenceStore(layer, clientKind, filePath: null, isReadOnly: true, fileSystem: null, PlainJsonPreferenceCodec.Instance, overrides, logger);
    }

    public T Get<T>(PreferenceKey<T> key)
    {
        CheckKey(key);
        string? overrideText;
        JsonNode? node;
        lock (_lock)
        {
            _unclaimedOverridePaths.Remove(key.Path);
            _overrides.TryGetValue(key.Path, out overrideText);
            node = _values.TryGetPropertyValue(key.Path, out var stored) ? stored?.DeepClone() : null;
        }

        if (overrideText is not null)
        {
            if (TryConvertOverride<T>(overrideText, out var overridden))
                return overridden;
            _logger.LogWarning("The command line value '{OverrideText}' of {Key} is no {ValueType}, using the stored value", overrideText, key, typeof(T).Name);
        }
        if (node is null)
            return key.DefaultValue;
        try
        {
            return node.Deserialize<T>(_serializerOptions) ?? key.DefaultValue;
        }
        catch (JsonException exception)
        {
            // Eg. edited by hand, or written by another version
            _logger.LogDebug("The stored value of {Key} is no {ValueType}, using its default: {ErrorMessage}", key, typeof(T).Name, exception.Message);
            return key.DefaultValue;
        }
    }

    public void Set<T>(PreferenceKey<T> key, T value)
    {
        CheckKey(key);
        SetRaw(key.Path, JsonSerializer.SerializeToNode(value, _serializerOptions));
    }

    public void Reset<T>(PreferenceKey<T> key)
    {
        CheckKey(key);
        SetRaw(key.Path, null);
    }

    public IReadOnlyList<string> GetPaths()
    {
        lock (_lock)
            return [.. _values.Select(property => property.Key).Union(_overrides.Keys)];
    }

    public JsonNode? GetRaw(string path)
    {
        lock (_lock)
        {
            _unclaimedOverridePaths.Remove(path);
            if (_overrides.TryGetValue(path, out var overrideText))
                return ParseOverride(overrideText);
            return _values.TryGetPropertyValue(path, out var node) ? node?.DeepClone() : null;
        }
    }

    public void SetRaw(string path, JsonNode? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        List<string> externalPaths;
        lock (_lock)
        {
            // An override is a starting value for this launch, not a lock, so writing the path drops it
            var hadOverride = _overrides.Remove(path);
            _unclaimedOverridePaths.Remove(path);
            var hasValue = _values.TryGetPropertyValue(path, out var existing);
            if (!hadOverride && (value is null ? !hasValue : hasValue && JsonNode.DeepEquals(existing, value)))
                return;
            if (value is null)
                _values.Remove(path);
            else
                _values[path] = value.DeepClone();
            _pendingChanges[path] = value?.DeepClone();
            externalPaths = Save();
        }
        _logger.LogTrace("Changed {Path} of the {Layer} preferences", path, Layer);
        RaiseChanged(path, isExternal: false);
        foreach (var externalPath in externalPaths)
            RaiseChanged(externalPath, isExternal: true);
    }

    public void Clear()
    {
        List<string> clearedPaths;
        lock (_lock)
        {
            clearedPaths = [.. _values.Select(property => property.Key)];
            foreach (var path in clearedPaths)
                _pendingChanges[path] = null;
            _values.Clear();
            _isClearPending = true;
            Save();
        }
        _logger.LogInformation("Cleared the {Layer} preferences {FilePath}", Layer, FilePath ?? "in memory");
        foreach (var path in clearedPaths)
            RaiseChanged(path, isExternal: false);
    }

    public IReadOnlyList<string> GetUnclaimedOverridePaths()
    {
        lock (_lock)
            return [.. _unclaimedOverridePaths];
    }

    /// <summary>
    /// Stops following the file. Changes made after it are still saved.
    /// </summary>
    public void Dispose()
    {
        _subscription?.Dispose();
    }

    private void CheckKey<T>(PreferenceKey<T> key)
    {
        if (key.Layer != Layer || key.ClientKind != ClientKind)
            throw new ArgumentException($"The key {key} belongs to another store than this one of the {Layer} layer{(ClientKind is null ? "" : $" of {ClientKind}")}. Ask the store of its layer.", nameof(key));
    }

    private static bool TryConvertOverride<T>(string text, out T value)
    {
        value = default!;
        if (typeof(T) == typeof(string))
        {
            value = (T)(object)text;
            return true;
        }
        try
        {
            var converted = JsonSerializer.Deserialize<T>(text, _serializerOptions);
            if (converted is null)
                return false;
            value = converted;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static JsonNode ParseOverride(string text)
    {
        try
        {
            return JsonNode.Parse(text) ?? JsonValue.Create(text);
        }
        catch (JsonException)
        {
            // Plain text, eg. a name, is a string
            return JsonValue.Create(text);
        }
    }

    /// <summary>
    /// Follows the file through a VFS subscription, so the changes of other runtimes are read
    /// </summary>
    private void Follow(IVirtualFileSystem vfs)
    {
        if (!VFSPath.TryFromNativePath(FilePath!, out var vfsPath))
        {
            _logger.LogWarning("{FilePath} has no VFS path, so changes of other runtimes are not seen", FilePath);
            return;
        }
        _subscription = vfs.Subscribe(VFSWatchRequest.ForFile(vfsPath, new VFSReason("preferences", Layer.ToString())) with { Priority = VFSWatchPriority.High },
            _ => ReadExternalChanges());
        // Changes may have been missed while it was not awake
        _subscription.StateChanged += (_, e) =>
        {
            if (e.State == VFSWatchState.Awake)
                ReadExternalChanges();
        };
    }

    private void ReadExternalChanges()
    {
        List<string> changedPaths;
        lock (_lock)
        {
            byte[] data;
            try
            {
                if (!_fileSystem!.File.Exists(FilePath!))
                    return;
                data = ReadAllBytesShared(FilePath!);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogDebug("Could not read the changed {Layer} preferences {FilePath}: {ErrorMessage}", Layer, FilePath, exception.Message);
                return;
            }
            if (_lastWrittenData is not null && data.AsSpan().SequenceEqual(_lastWrittenData))
                return; // Our own write
            JsonObject fileValues;
            try
            {
                fileValues = _codec.Decode(data);
            }
            catch (FormatException exception)
            {
                _logger.LogDebug("Ignoring the changed {Layer} preferences {FilePath}, as they cannot be read: {ErrorMessage}", Layer, FilePath, exception.Message);
                return;
            }
            changedPaths = Diff(_values, fileValues);
            _values = fileValues;
        }
        if (changedPaths.Count > 0)
            _logger.LogDebug("Another runtime changed {PathCount} paths of the {Layer} preferences {FilePath}", changedPaths.Count, Layer, FilePath);
        foreach (var path in changedPaths)
            RaiseChanged(path, isExternal: true);
    }

    /// <summary>
    /// Locks the file, reads it again, merges the pending changes into it, writes it atomically and unlocks it
    /// </summary>
    /// <returns>The paths other runtimes changed meanwhile, now taken over</returns>
    /// <remarks>Must be called under the lock. A failed save is logged, and its changes are saved with the next one.</remarks>
    private List<string> Save()
    {
        if (IsReadOnly || FilePath is null)
        {
            _pendingChanges.Clear();
            _isClearPending = false;
            return [];
        }

        try
        {
            _fileSystem!.Directory.CreateDirectory(_fileSystem.Path.GetDirectoryName(FilePath)!);
            using var fileLock = OpenLock(FilePath + LockSuffix);
            var merged = _isClearPending ? [] : ReadFileOrEmpty() ?? (JsonObject)_values.DeepClone();
            foreach (var (path, value) in _pendingChanges)
            {
                if (value is null)
                    merged.Remove(path);
                else
                    merged[path] = value.DeepClone();
            }

            var data = _codec.Encode(merged);
            var temporaryPath = $"{FilePath}.{Guid.NewGuid():N}.tmp";
            _fileSystem.File.WriteAllBytes(temporaryPath, data);
            _fileSystem.File.Move(temporaryPath, FilePath, overwrite: true);
            _lastWrittenData = data;

            var externalPaths = Diff(_values, merged);
            _values = merged;
            _pendingChanges.Clear();
            _isClearPending = false;
            return externalPaths;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Could not save the {Layer} preferences {FilePath}, keeping the changes for the next save: {ErrorMessage}", Layer, FilePath, exception.Message);
            return [];
        }
    }

    /// <returns>The values of the file; empty if it does not exist; <c>null</c> if it cannot be read, which is logged</returns>
    private JsonObject? ReadFileOrEmpty()
    {
        try
        {
            if (!_fileSystem!.File.Exists(FilePath!))
                return [];
            return _codec.Decode(ReadAllBytesShared(FilePath!));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException)
        {
            _logger.LogWarning("Could not read the {Layer} preferences {FilePath}, using what is known so far: {ErrorMessage}", Layer, FilePath, exception.Message);
            return null;
        }
    }

    /// <remarks>Lets other runtimes replace the file meanwhile, as they write atomically.</remarks>
    private byte[] ReadAllBytesShared(string filePath)
    {
        using var stream = _fileSystem!.FileStream.New(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private FileSystemStream OpenLock(string lockPath)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return _fileSystem!.FileStream.New(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException exception) when (attempt < LockAttempts && exception is not FileNotFoundException and not DirectoryNotFoundException)
            {
                // Held by another runtime saving its changes
                Thread.Sleep(LockRetryDelay);
            }
        }
    }

    /// <returns>The paths whose values differ between <paramref name="before"/> and <paramref name="after"/></returns>
    private static List<string> Diff(JsonObject before, JsonObject after)
    {
        var paths = new List<string>();
        foreach (var path in before.Select(property => property.Key).Union(after.Select(property => property.Key)))
        {
            before.TryGetPropertyValue(path, out var beforeValue);
            after.TryGetPropertyValue(path, out var afterValue);
            if (!JsonNode.DeepEquals(beforeValue, afterValue) || before.ContainsKey(path) != after.ContainsKey(path))
                paths.Add(path);
        }
        return paths;
    }

    private void RaiseChanged(string path, bool isExternal)
    {
        try
        {
            Changed?.Invoke(this, new PreferenceChangedEventArgs(path, isExternal));
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "A handler of the change of {Path} in the {Layer} preferences failed", path, Layer);
        }
    }

    private const string LockSuffix = ".lock";
    private const int LockAttempts = 50;
    private static readonly TimeSpan LockRetryDelay = TimeSpan.FromMilliseconds(20);
    private static readonly JsonSerializerOptions _serializerOptions = new() { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private readonly IFileSystem? _fileSystem;
    private readonly IPreferenceCodec _codec;
    private readonly ILogger<PreferenceStore> _logger;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, string> _overrides = [];
    private readonly HashSet<string> _unclaimedOverridePaths = [];
    private readonly Dictionary<string, JsonNode?> _pendingChanges = [];
    private JsonObject _values = [];
    private bool _isClearPending;
    private byte[]? _lastWrittenData;
    private IVFSWatchSubscription? _subscription;
}
