namespace Cellini.Core.Desktop;

/// <summary>
/// Answers of a <see cref="IDesktopShell"/> per file type, eg. the default application of <c>.txt</c>, kept for <see cref="Lifetime"/>
/// </summary>
/// <remarks>
/// The lifetime covers changes the shell is not told about, eg. the user picking another default application.
/// Thread-safe.
/// </remarks>
internal sealed class DesktopShellCache<TValue>
{
    public static TimeSpan Lifetime { get; } = TimeSpan.FromSeconds(30);

    public DesktopShellCache(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public bool TryGetValue(string key, out TValue value)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(key, out var entry) && _timeProvider.GetUtcNow() - entry.StoredTime < Lifetime)
            {
                value = entry.Value;
                return true;
            }
        }
        value = default!;
        return false;
    }

    public void SetValue(string key, TValue value)
    {
        lock (_lock)
            _entries[key] = (value, _timeProvider.GetUtcNow());
    }

    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, (TValue Value, DateTimeOffset StoredTime)> _entries = new(StringComparer.OrdinalIgnoreCase);
}
