using Avalonia.Controls;

namespace Cellini.AvaloniaUI.Widgets;

/// <summary>
/// Explorer-like browser composed of the pane widgets. To be bound to a <see cref="GUILib.Widgets.FacetBrowserWidgetViewModel"/>.
/// </summary>
public partial class FacetBrowserWidget : UserControl
{
    public FacetBrowserWidget()
    {
        InitializeComponent();
    }
}
