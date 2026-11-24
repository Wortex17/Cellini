using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace Cellini.Core.Imaging;

/// <summary>
/// An image as encoded file, eg. an application's icon as PNG. Lets Core hand images to clients without depending on an image library;
/// each client decodes it with its own, eg. into an Avalonia bitmap.
/// </summary>
/// <remarks>
/// Immutable: the bytes are copied on creation and only handed out read-only. The header is checked on creation, the image data is not.
/// Equal images have the same format and the same bytes.
/// </remarks>
public sealed class EncodedImage : IEquatable<EncodedImage>
{
    public EncodedImageFormat Format { get; }

    /// <returns>The width in pixels, as the header states it</returns>
    public int PixelWidth { get; }

    /// <returns>The height in pixels, as the header states it</returns>
    public int PixelHeight { get; }

    /// <returns>The encoded file, eg. the PNG</returns>
    public ReadOnlyMemory<byte> Bytes => _bytes;

    /// <returns>A new read-only stream over <see cref="Bytes"/>, eg. for a decoder</returns>
    public Stream OpenRead() => new MemoryStream(_bytes, writable: false);

    /// <returns>An image of a copy of <paramref name="bytes"/></returns>
    /// <exception cref="ArgumentException">When <paramref name="bytes"/> does not start with a PNG signature and header</exception>
    public static EncodedImage FromPng(ReadOnlySpan<byte> bytes)
        => TryFromPng(bytes, out var image) ? image : throw new ArgumentException($"The {bytes.Length} bytes are no PNG: they lack the PNG signature or header.", nameof(bytes));

    /// <returns>Whether <paramref name="bytes"/> start like a PNG; <paramref name="image"/> then holds an image of a copy of them</returns>
    public static bool TryFromPng(ReadOnlySpan<byte> bytes, [NotNullWhen(true)] out EncodedImage? image)
    {
        image = TryReadPngSize(bytes, out var width, out var height) ? new EncodedImage(EncodedImageFormat.Png, bytes.ToArray(), width, height) : null;
        return image is not null;
    }

    public bool Equals(EncodedImage? other)
        => other is not null && (ReferenceEquals(this, other) || (other.Format == Format && other._hashCode == _hashCode && other._bytes.AsSpan().SequenceEqual(_bytes)));

    public override bool Equals(object? obj) => obj is EncodedImage other && Equals(other);

    public override int GetHashCode() => _hashCode;

    public override string ToString() => $"{Format} {PixelWidth}x{PixelHeight}, {_bytes.Length} bytes";

    /// <summary>
    /// Takes <paramref name="bytes"/> without copying, for encoders that hand over a new array they keep no reference to
    /// </summary>
    internal static EncodedImage FromOwnedPng(byte[] bytes)
        => TryReadPngSize(bytes, out var width, out var height)
            ? new EncodedImage(EncodedImageFormat.Png, bytes, width, height)
            : throw new ArgumentException($"The {bytes.Length} bytes are no PNG: they lack the PNG signature or header.", nameof(bytes));

    private EncodedImage(EncodedImageFormat format, byte[] bytes, int pixelWidth, int pixelHeight)
    {
        Format = format;
        _bytes = bytes;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        var hash = new HashCode();
        hash.Add(format);
        hash.AddBytes(bytes);
        _hashCode = hash.ToHashCode();
    }

    /// <summary>
    /// Reads the size from the signature and the <c>IHDR</c> chunk, which every PNG starts with
    /// </summary>
    private static bool TryReadPngSize(ReadOnlySpan<byte> bytes, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (bytes.Length < 24 || !bytes[..8].SequenceEqual(PngSignature) || !bytes[12..16].SequenceEqual("IHDR"u8))
            return false;
        width = BinaryPrimitives.ReadInt32BigEndian(bytes[16..]);
        height = BinaryPrimitives.ReadInt32BigEndian(bytes[20..]);
        return width > 0 && height > 0;
    }

    private static ReadOnlySpan<byte> PngSignature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly byte[] _bytes;
    private readonly int _hashCode;
}
