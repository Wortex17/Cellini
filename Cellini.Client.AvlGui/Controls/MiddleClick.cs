using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace Cellini.Client.AvlGui.Controls;

/// <summary>
/// Runs a command when an element is clicked with the middle mouse button, eg. to open a menu entry in a new window like web browsers do.
/// </summary>
/// <remarks>
/// Set <see cref="CommandProperty"/> on the element, also via a style or a control theme, eg. for menu items.
/// Inside a menu, the middle click closes the menu like a regular click does.
/// </remarks>
public static class MiddleClick
{
    public static readonly AttachedProperty<ICommand?> CommandProperty = AvaloniaProperty.RegisterAttached<InputElement, ICommand?>("Command", typeof(MiddleClick));

    public static ICommand? GetCommand(InputElement element) => element.GetValue(CommandProperty);

    public static void SetCommand(InputElement element, ICommand? value) => element.SetValue(CommandProperty, value);

    static MiddleClick()
    {
        CommandProperty.Changed.AddClassHandler<InputElement>(HandleCommandChanged);
    }

    private static void HandleCommandChanged(InputElement element, AvaloniaPropertyChangedEventArgs e)
    {
        element.RemoveHandler(InputElement.PointerReleasedEvent, HandlePointerReleased);
        // Tunnel to run before the element's own handling: a menu closes on any release, which clears the entry's data context and so its bound command
        if (e.NewValue is not null)
            element.AddHandler(InputElement.PointerReleasedEvent, HandlePointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private static void HandlePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Middle || sender is not InputElement element)
            return;
        // Released outside the element, ie. the click was dragged away
        if (!new Rect(element.Bounds.Size).Contains(e.GetPosition(element)))
            return;
        if (GetCommand(element) is not { } command || !command.CanExecute(null))
            return;

        e.Handled = true;
        (element as MenuItem)?.FindLogicalAncestorOfType<MenuBase>()?.Close();
        command.Execute(null);
    }
}
