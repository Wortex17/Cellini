using Avalonia.Controls;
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
    }

    private AddressBarViewModel? ViewModel => DataContext as AddressBarViewModel;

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
