using System.Text.Json.Nodes;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Windowing;

namespace Cellini.GUILib.Sessions;

/// <summary>
/// Moves preferences that were kept in the app preferences before there were sessions to the session level
/// </summary>
public static class LegacyPreferencesMigration
{
    /// <returns>Whether <paramref name="appPreferences"/> hold keys that belong to a session now</returns>
    public static bool HasSessionKeys(IUserPreferences appPreferences) => appPreferences.GetKeys().Any(IsSessionKey);

    /// <summary>
    /// Moves the session keys from <paramref name="appPreferences"/> to <paramref name="sessionPreferences"/>, ie. the last window placement and the layouts per context.
    /// Keys the session already has are only removed from the app preferences.
    /// </summary>
    public static void MoveSessionKeys(IUserPreferences appPreferences, IUserPreferences sessionPreferences)
    {
        foreach (var key in appPreferences.GetKeys().Where(IsSessionKey))
        {
            if (!sessionPreferences.TryGetValue<JsonNode>(key, out _) && appPreferences.TryGetValue<JsonNode>(key, out var value))
                sessionPreferences.SetValue(key, value);
            appPreferences.RemoveValue(key);
        }
    }

    private static bool IsSessionKey(string key) => key == WindowPlacementStore.LastPlacementKey || key.StartsWith("context.", StringComparison.Ordinal);
}
