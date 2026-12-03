using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cellini.Core.Preferences;

/// <summary>
/// The default codec: indented JSON in UTF-8, readable and editable by hand.
/// </summary>
public sealed class PlainJsonPreferenceCodec : IPreferenceCodec
{
    public static PlainJsonPreferenceCodec Instance { get; } = new();

    public byte[] Encode(JsonObject values)
    {
        return Encoding.UTF8.GetBytes(values.ToJsonString(_writeOptions));
    }

    public JsonObject Decode(ReadOnlySpan<byte> data)
    {
        // A byte order mark, eg. written by an editor, is no part of the JSON
        if (data.StartsWith(Encoding.UTF8.Preamble))
            data = data[Encoding.UTF8.Preamble.Length..];
        if (data.IsEmpty)
            return [];
        try
        {
            return JsonNode.Parse(data) as JsonObject ?? throw new FormatException("The preference file holds no JSON object.");
        }
        catch (JsonException exception)
        {
            throw new FormatException($"The preference file is no valid JSON: {exception.Message}", exception);
        }
    }

    private static readonly JsonSerializerOptions _writeOptions = new() { WriteIndented = true };
}
