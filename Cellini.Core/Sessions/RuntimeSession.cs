namespace Cellini.Core.Sessions;

/// <summary>
/// One launch of the app. A pure scope: a fresh id on every launch, no persisted preferences. See design/UserPreferences.md, "RuntimeSession".
/// </summary>
/// <param name="IsReadOnly">Whether the runtime keeps all preferences in memory and never writes them, <c>--preferences readonly</c>.</param>
public sealed record RuntimeSession(Guid Id, bool IsReadOnly)
{
    /// <returns>A new RuntimeSession with a fresh id</returns>
    public static RuntimeSession Create(bool isReadOnly) => new(Guid.NewGuid(), isReadOnly);
}
