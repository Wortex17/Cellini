using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using Cellini.Core.Imaging;

namespace Cellini.Client.AvlGui.Converters;

/// <summary>
/// Converts an <see cref="EncodedImage"/> from a view model, eg. an application's icon, to a <see cref="Bitmap"/>
/// </summary>
/// <remarks>
/// Keeps one bitmap per image as long as the image lives, so a menu opened again does not decode its icons again.
/// Images that cannot be decoded show nothing.
/// </remarks>
public sealed class EncodedImageBitmapConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not EncodedImage image)
            return null;
        lock (Bitmaps)
        {
            if (Bitmaps.TryGetValue(image, out var bitmap))
                return bitmap;
            try
            {
                using var stream = image.OpenRead();
                bitmap = new Bitmap(stream);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException or NotSupportedException)
            {
                return null;
            }
            Bitmaps.Add(image, bitmap);
            return bitmap;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    public static readonly EncodedImageBitmapConverter Instance = new();

    private static readonly ConditionalWeakTable<EncodedImage, Bitmap> Bitmaps = [];
}
