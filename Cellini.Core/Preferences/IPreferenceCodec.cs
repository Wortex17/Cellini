using System.Text.Json.Nodes;

namespace Cellini.Core.Preferences;

/// <summary>
/// Turns the values of a preference file into its bytes and back, eg. plain JSON. Prepared for encryption, which swaps in another codec.
/// </summary>
/// <remarks>
/// A file holds one JSON object with a property per preference path. Thread safe.
/// </remarks>
public interface IPreferenceCodec
{
    byte[] Encode(JsonObject values);

    /// <exception cref="FormatException">When <paramref name="data"/> holds no object of values, eg. a broken or foreign file.</exception>
    JsonObject Decode(ReadOnlySpan<byte> data);
}
