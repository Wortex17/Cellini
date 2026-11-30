using System.Globalization;
using System.Text;

namespace Cellini.Core.Text;

/// <summary>
/// Percent-encoding of names in readable paths, eg. <see cref="VFS.VFSPath"/> and node paths.
/// </summary>
/// <remarks>
/// Encodes only <c>%</c>, <c>/</c>, <c>?</c>, <c>#</c> and control characters, not every character URIs reserve, so paths stay readable.
/// Decoding accepts any percent-encoded UTF-8.
/// </remarks>
internal static class PercentEncoding
{
    /// <param name="encodeTrailingColon">Whether to also encode the last <c>:</c> of a name ending with <c>:</c>, as node paths need.</param>
    public static void AppendEncoded(StringBuilder builder, string name, bool encodeTrailingColon = false)
    {
        Span<byte> utf8Buffer = stackalloc byte[4];
        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            var mustEncode = character is '%' or '/' or '?' or '#'
                || char.IsControl(character)
                || (encodeTrailingColon && character == ':' && index == name.Length - 1);
            if (!mustEncode)
            {
                builder.Append(character);
                continue;
            }

            // Characters we encode are all single UTF-16 units; encode their UTF-8 bytes
            var byteCount = Encoding.UTF8.GetBytes([character], utf8Buffer);
            foreach (var value in utf8Buffer[..byteCount])
                builder.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
        }
    }

    /// <returns>Whether <paramref name="encoded"/> only holds valid escapes, ie. a <c>%</c> followed by two hex digits.</returns>
    public static bool TryDecode(string encoded, out string decoded)
    {
        decoded = encoded;
        if (!encoded.Contains('%'))
            return true;

        var bytes = new List<byte>();
        var builder = new StringBuilder();
        for (var index = 0; index < encoded.Length; index++)
        {
            if (encoded[index] == '%')
            {
                if (index + 2 >= encoded.Length || !byte.TryParse(encoded.AsSpan(index + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
                    return false;
                bytes.Add(value);
                index += 2;
                continue;
            }

            FlushBytes();
            builder.Append(encoded[index]);
        }
        FlushBytes();
        decoded = builder.ToString();
        return true;

        void FlushBytes()
        {
            if (bytes.Count == 0)
                return;
            builder.Append(Encoding.UTF8.GetString([.. bytes]));
            bytes.Clear();
        }
    }
}
