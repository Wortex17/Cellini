using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Cellini.Core.Preferences;
using Cellini.UI.Threading;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.UI.Preferences;

/// <summary>
/// <see cref="IUserPreferences"/> over the raw API of an <see cref="IPreferenceStore"/> of Core, for keys only known at runtime, eg. per column or per window.
/// See design/UserPreferences.md.
/// </summary>
/// <remarks>
/// Values are kept as JSON in the store, enums by name. A value that cannot be read as the asked type counts as missing.
/// The store may raise its changes on any thread, eg. when another runtime changed its file. Given a dispatcher, <see cref="Changed"/> is raised on the UI thread:
/// at once for changes made there, posted for the others.
/// Dispose to stop following the store. The store stays open, it is owned by the caller.
/// </remarks>
public sealed class UserPreferences : IUserPreferences, IDisposable
{
    public IPreferenceStore Store { get; }

    public event EventHandler<UserPreferencesChangedEventArgs>? Changed;

    /// <summary>
    /// Keeps the preferences in memory only, eg. for tests, offscreen windows and perf checks
    /// </summary>
    public UserPreferences() : this(PreferenceStore.CreateInMemory(PreferenceLayer.Client, InMemoryClientKind, NullLogger<PreferenceStore>.Instance))
    {
    }

    /// <param name="dispatcher">Raises <see cref="Changed"/> on the UI thread; <c>null</c> to raise it on the thread of the store</param>
    public UserPreferences(IPreferenceStore store, IUIDispatcher? dispatcher = null)
    {
        Store = store;
        _dispatcher = dispatcher;
        store.Changed += HandleStoreChanged;
    }

    public void Dispose()
    {
        Store.Changed -= HandleStoreChanged;
    }

    public IReadOnlyList<string> GetKeys() => Store.GetPaths();

    public bool TryGetValue<T>(string key, [MaybeNullWhen(false)] out T value)
    {
        var node = Store.GetRaw(key);
        if (node is null)
        {
            value = default;
            return false;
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

    public void SetValue<T>(string key, T value) => Store.SetRaw(key, JsonSerializer.SerializeToNode(value, SerializerOptions));

    public bool RemoveValue(string key)
    {
        if (Store.GetRaw(key) is null)
            return false;
        Store.SetRaw(key, null);
        return true;
    }

    public void Clear() => Store.Clear();

    private const string InMemoryClientKind = "memory";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private void HandleStoreChanged(object? sender, PreferenceChangedEventArgs e)
    {
        if (_dispatcher is null || _dispatcher.CheckAccess())
            Changed?.Invoke(this, new UserPreferencesChangedEventArgs(e.Path));
        else
            _dispatcher.Post(() => Changed?.Invoke(this, new UserPreferencesChangedEventArgs(e.Path)));
    }

    private readonly IUIDispatcher? _dispatcher;
}
