using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Cellini.Core.Imaging;

namespace Cellini.Core.Tests.Imaging;

public class PngEncoderTests
{
    [Fact]
    public void EncodeBgra_WritesRgbaRowsInChunks()
    {
        // Opaque red, half transparent blue
        var image = PngEncoder.EncodeBgra(2, 1, [0, 0, 255, 255, 255, 0, 0, 128]);
        var png = image.Bytes.ToArray();

        Assert.Equal(EncodedImageFormat.Png, image.Format);
        Assert.Equal((2, 1), (image.PixelWidth, image.PixelHeight));
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);
        var chunks = ReadChunks(png[8..]);
        Assert.Equal(["IHDR", "IDAT", "IEND"], chunks.Select(chunk => chunk.Type));
        Assert.Equal([0, 0, 0, 2, 0, 0, 0, 1, 8, 6, 0, 0, 0], chunks[0].Data);
        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(new MemoryStream(chunks[1].Data), CompressionMode.Decompress))
            zlib.CopyTo(inflated);
        Assert.Equal([0, 255, 0, 0, 255, 0, 0, 255, 128], inflated.ToArray());
        // The well-known checksum of an empty IEND chunk
        Assert.Equal(0xAE426082u, chunks[2].Crc);
    }

    [Fact]
    public void EncodeBgra_WrongPixelCount_Throws()
    {
        Assert.Throws<ArgumentException>(() => PngEncoder.EncodeBgra(2, 2, new byte[4]));
    }

    private static List<(string Type, byte[] Data, uint Crc)> ReadChunks(byte[] bytes)
    {
        var chunks = new List<(string, byte[], uint)>();
        var offset = 0;
        while (offset < bytes.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset));
            var type = Encoding.ASCII.GetString(bytes, offset + 4, 4);
            var data = bytes[(offset + 8)..(offset + 8 + length)];
            var crc = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset + 8 + length));
            chunks.Add((type, data, crc));
            offset += 12 + length;
        }
        return chunks;
    }
}
