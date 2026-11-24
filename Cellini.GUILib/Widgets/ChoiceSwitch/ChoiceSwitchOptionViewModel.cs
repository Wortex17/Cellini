using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.GUILib.Widgets.ChoiceSwitch;

/// <summary>
/// One option of a <see cref="ChoiceSwitchViewModel"/>
/// </summary>
public sealed class ChoiceSwitchOptionViewModel(object value, string label, string iconName) : ObservableObject
{
    /// <summary>
    /// What the option stands for, eg. an enum value. Compared with <see cref="object.Equals(object?)"/>.
    /// </summary>
    public object Value { get; } = value;

    public string Label { get; } = label;

    /// <summary>
    /// Name of the option's icon. Clients map it to their icon set; the Avalonia client reads it as a Material icon kind, eg. <c>WeatherSunny</c>.
    /// </summary>
    public string IconName { get; } = iconName;

    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetProperty(ref _isSelected, value);
    }

    private bool _isSelected;
}
