using System.Globalization;
using Avalonia.Data.Converters;
using Material.Icons;

namespace Cellini.Client.AvlGui.Converters;

/// <summary>
/// Converts an icon name from a view model, eg. <c>WeatherSunny</c>, to a <see cref="MaterialIconKind"/>
/// </summary>
/// <remarks>Unknown names show a question mark, so a typo is visible instead of failing the binding.</remarks>
public sealed class MaterialIconKindConverter : IValueConverter
{
    public static MaterialIconKind Convert(string? iconName)
        => Enum.TryParse<MaterialIconKind>(iconName, out var kind) ? kind : MaterialIconKind.HelpCircleOutline;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Convert(value as string);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    public static readonly MaterialIconKindConverter Instance = new();
}
