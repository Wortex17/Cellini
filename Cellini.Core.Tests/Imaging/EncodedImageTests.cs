using Cellini.Core.Imaging;

namespace Cellini.Core.Tests.Imaging;

public class EncodedImageTests
{
    [Fact]
    public void FromPng_ReadsSizeAndCopiesBytes()
    {
        var bytes = PngEncoder.EncodeBgra(3, 2, new byte[3 * 2 * 4]).Bytes.ToArray();

        var image = EncodedImage.FromPng(bytes);
        bytes[^1] ^= 0xFF;

        Assert.Equal(EncodedImageFormat.Png, image.Format);
        Assert.Equal((3, 2), (image.PixelWidth, image.PixelHeight));
        Assert.NotEqual(bytes, image.Bytes.ToArray());
    }

    [Fact]
    public void FromPng_NoPng_Throws()
    {
        Assert.Throws<ArgumentException>(() => EncodedImage.FromPng([1, 2, 3]));
        Assert.False(EncodedImage.TryFromPng("<svg/>"u8, out _));
    }

    [Fact]
    public void SameBytes_AreEqual()
    {
        var first = PngEncoder.EncodeBgra(1, 1, [1, 2, 3, 255]);
        var second = EncodedImage.FromPng(first.Bytes.Span);
        var other = PngEncoder.EncodeBgra(1, 1, [3, 2, 1, 255]);

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.NotEqual(first, other);
    }
}
