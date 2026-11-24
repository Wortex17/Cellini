using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.GUILib.Widgets.ChoiceMenu;

/// <summary>
/// One option of a <see cref="ChoiceMenuViewModel"/>
/// </summary>
public sealed class ChoiceMenuOptionViewModel : ObservableObject
{
    /// <summary>
    /// What the option stands for, eg. an enum value. Compared with <see cref="object.Equals(object?)"/>.
    /// </summary>
    public object Value { get; }

    public string Label { get; }

    /// <summary>
    /// Name of the option's icon. Clients map it to their icon set; the Avalonia client reads it as a Material icon kind, eg. <c>WeatherNight</c>.
    /// </summary>
    public string IconName { get; }

    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetProperty(ref _isSelected, value);
    }

    /// <summary>
    /// Selects this option in its menu
    /// </summary>
    public IRelayCommand SelectCommand { get; }

    public ChoiceMenuOptionViewModel(object value, string label, string iconName)
    {
        Value = value;
        Label = label;
        IconName = iconName;
        SelectCommand = new RelayCommand(() => _menu?.SelectValue(Value));
    }

    /// <summary>
    /// Called once by the menu the option is added to
    /// </summary>
    internal void AttachTo(ChoiceMenuViewModel menu) => _menu = menu;

    private ChoiceMenuViewModel? _menu;
    private bool _isSelected;
}
