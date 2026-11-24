using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Cellini.GUILib.Widgets.NodeActions;

namespace Cellini.AvaloniaUI.Widgets;

/// <summary>
/// Modal dialog asking before an action runs on several nodes, see <see cref="NodeActionConfirmationViewModel"/>.
/// Closes once answered; closing it otherwise cancels.
/// </summary>
public partial class NodeActionConfirmationWindow : Window
{
    public NodeActionConfirmationWindow()
    {
        InitializeComponent();
    }

    public NodeActionConfirmationWindow(NodeActionConfirmationViewModel confirmation) : this()
    {
        DataContext = confirmation;
        confirmation.Completed += (_, _) => Close();
        Closed += (_, _) => confirmation.Cancel();
        // Running an entry may open a window in front of the dialog; bring the dialog back, so further entries can be picked
        AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (e.Source is Button button && button.Classes.Contains("confirmation-item"))
                Dispatcher.UIThread.Post(Activate, DispatcherPriority.Background);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>
    /// Shows <paramref name="confirmation"/> as modal dialog of <paramref name="owner"/> until it is answered
    /// </summary>
    public static Task ShowAsync(NodeActionConfirmationViewModel confirmation, Window owner) => new NodeActionConfirmationWindow(confirmation).ShowDialog(owner);
}
