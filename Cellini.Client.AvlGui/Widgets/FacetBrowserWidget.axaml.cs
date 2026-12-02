using Avalonia.Controls;

namespace Cellini.Client.AvlGui.Widgets;

/// <summary>
/// Explorer-like browser composed of the pane widgets. To be bound to a <see cref="UI.Widgets.FacetBrowserWidgetViewModel"/>.
/// </summary>
public partial class FacetBrowserWidget : UserControl
{
    public FacetBrowserWidget()
    {
        InitializeComponent();
    }
}
