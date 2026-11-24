using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Cellini.GUILib.Widgets.AddressBar;

namespace Cellini.AvaloniaUI.Widgets;

public partial class AddressBarWidget : UserControl
{
    public AddressBarWidget()
    {
        InitializeComponent();
        // The history changes with every navigation, so list it only when a menu opens; the flyouts are reached via their buttons, see docs/AvaloniaQuirks.md
        ((PopupFlyoutBase)BackButton.ContextFlyout!).Opening += HandleHistoryFlyoutOpening;
        ((PopupFlyoutBase)ForwardButton.ContextFlyout!).Opening += HandleHistoryFlyoutOpening;
    }

    private AddressBarViewModel? ViewModel => DataContext as AddressBarViewModel;

    private void HandleHistoryFlyoutOpening(object? sender, EventArgs e)
    {
        ViewModel?.RefreshHistoryItems();
    }

    private void HandleAddressPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Crumb buttons handle their own presses, so this only fires for empty space and separators
        if (ViewModel is not { IsEditing: false } viewModel)
            return;

        viewModel.BeginEditCommand.Execute(null);
        e.Handled = true;
        // The text box only becomes visible with the next layout pass
        Dispatcher.UIThread.Post(() =>
        {
            AddressTextBox.Focus();
            AddressTextBox.SelectAll();
        });
    }

    private void HandleAddressKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                ViewModel?.SubmitEditCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                ViewModel?.CancelEditCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void HandleAddressLostFocus(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { IsEditing: true } viewModel)
            viewModel.CancelEditCommand.Execute(null);
    }
}
