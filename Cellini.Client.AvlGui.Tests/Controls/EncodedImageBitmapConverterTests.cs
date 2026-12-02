using System.Globalization;
using Avalonia.Media.Imaging;
using Cellini.Client.AvlGui.Converters;
using Cellini.Core.Imaging;

namespace Cellini.Client.AvlGui.Tests.Controls;

/// <remarks>The headless platform does not decode images (every bitmap is a 1x1 stub), so decoding itself is checked with the snapshot tool.</remarks>
public class EncodedImageBitmapConverterTests
{
    [Fact]
    public Task SameImage_GivesSameBitmap() => Headless.Run(() =>
    {
        var image = PngEncoder.EncodeBgra(2, 1, [0, 0, 255, 255, 255, 0, 0, 128]);

        var bitmap = EncodedImageBitmapConverter.Instance.Convert(image, typeof(Bitmap), null, CultureInfo.InvariantCulture);
        var again = EncodedImageBitmapConverter.Instance.Convert(image, typeof(Bitmap), null, CultureInfo.InvariantCulture);

        Assert.IsType<Bitmap>(bitmap);
        Assert.Same(bitmap, again);
    });

    [Fact]
    public void NoImage_ShowsNothing()
    {
        Assert.Null(EncodedImageBitmapConverter.Instance.Convert(null, typeof(Bitmap), null, CultureInfo.InvariantCulture));
    }
}
