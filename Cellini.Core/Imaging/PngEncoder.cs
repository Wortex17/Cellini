using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Cellini.Core.Imaging;

/// <summary>
/// Writes pixels as PNG <see cref="EncodedImage"/>, eg. application icons read from the system, so clients get one image format whatever the platform's icons are
/// </summary>
/// <remarks>Minimal: 8 bit RGBA, no filtering, no interlacing. Meant for small images like icons.</remarks>
public static class PngEncoder
{
    /// <param name="bgra">Pixels top-down, 4 bytes each in the order blue, green, red, alpha (not premultiplied), as Windows bitmaps have them</param>
    /// <exception cref="ArgumentException">When <paramref name="bgra"/> does not hold <paramref name="width"/> * <paramref name="height"/> pixels</exception>
    public static EncodedImage EncodeBgra(int width, int height, ReadOnlySpan<byte> bgra)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (bgra.Length != width * height * 4)
            throw new ArgumentException($"{width}x{height} pixels need {width * height * 4} bytes, but {bgra.Length} were given.", nameof(bgra));

        // Each row starts with its filter type, 0 for none; pixels become RGBA
        var rows = new byte[height * (1 + width * 4)];
        for (var y = 0; y < height; y++)
        {
            var rowStart = y * (1 + width * 4);
            for (var x = 0; x < width; x++)
            {
                var source = (y * width + x) * 4;
                var target = rowStart + 1 + x * 4;
                rows[target] = bgra[source + 2];
                rows[target + 1] = bgra[source + 1];
                rows[target + 2] = bgra[source];
                rows[target + 3] = bgra[source + 3];
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(rows);

        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // Bits per channel
        header[9] = 6; // RGBA
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", compressed.ToArray());
        WriteChunk(png, "IEND", []);
        return EncodedImage.FromOwnedPng(png.ToArray());
    }

    private static void WriteChunk(Stream stream, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        // The checksum covers type and data
        var crc = UpdateCrc(UpdateCrc(0xFFFFFFFFu, typeBytes), data) ^ 0xFFFFFFFFu;
        BinaryPrimitives.WriteUInt32BigEndian(number, crc);
        stream.Write(number);
    }

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    private static uint[] CreateCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    private static readonly uint[] CrcTable = CreateCrcTable();
}
