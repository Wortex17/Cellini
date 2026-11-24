using Avalonia.Controls;
using Avalonia.Input;

namespace Cellini.AvaloniaUI.Widgets;

/// <summary>
/// Shows a <see cref="Cellini.GUILib.Widgets.ChoiceSwitch.ChoiceSwitchViewModel"/>: an icon button cycling through the options,
/// and a drop-down arrow listing all of them
/// </summary>
public partial class ChoiceSwitchWidget : UserControl
{
    public ChoiceSwitchWidget()
    {
        InitializeComponent();
    }

    private void HandleContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        OptionsButton.Flyout?.ShowAt(OptionsButton);
    }

    /// <summary>
    /// Closes the list once an option was picked.
    /// Not done on selection changes, as the list also selects the current option when it opens.
    /// </summary>
    private void HandleOptionTapped(object? sender, TappedEventArgs e)
    {
        OptionsButton.Flyout?.Hide();
    }
}
