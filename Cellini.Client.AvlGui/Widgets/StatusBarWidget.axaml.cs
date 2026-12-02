using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Cellini.UI.Widgets.StatusBar;

namespace Cellini.Client.AvlGui.Widgets;

public partial class StatusBarWidget : UserControl
{
    public StatusBarWidget()
    {
        InitializeComponent();
        // Sessions may have been added meanwhile, also by other processes; the flyout is reached via its button, see docs/AvaloniaQuirks.md
        ((PopupFlyoutBase)SettingsButton.Flyout!).Opening += HandleSettingsFlyoutOpening;
    }

    private void HandleSettingsFlyoutOpening(object? sender, EventArgs e)
    {
        (DataContext as StatusBarViewModel)?.SessionMenu?.Refresh();
    }
}
