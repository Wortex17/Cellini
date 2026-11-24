using Cellini.Core.Actions;
using Cellini.Core.Imaging;
using Cellini.GUILib.Widgets.NodeActions;

namespace Cellini.GUILib.Tests.Widgets;

public class NodeActionMenuItemViewModelTests
{
    [Fact]
    public void Target_SplitsLabelBeforeItsName()
    {
        var icon = PngEncoder.EncodeBgra(1, 1, [0, 0, 0, 255]);

        var item = new NodeActionMenuItemViewModel("Open with VLC media player", null, null, true, null, new NodeActionTarget("VLC media player", icon));

        Assert.Equal("Open with", item.LabelBeforeTarget);
        Assert.Equal("VLC media player", item.TargetName);
        Assert.Same(icon, item.TargetIcon);
    }

    [Fact]
    public void TargetNotEndingLabel_ShowsWholeLabel()
    {
        var item = new NodeActionMenuItemViewModel("Open", null, null, true, null, new NodeActionTarget("VLC media player", PngEncoder.EncodeBgra(1, 1, [0, 0, 0, 255])));

        Assert.Equal("Open", item.LabelBeforeTarget);
        Assert.False(item.HasTarget);
        Assert.False(item.HasTargetIcon);
    }
}
