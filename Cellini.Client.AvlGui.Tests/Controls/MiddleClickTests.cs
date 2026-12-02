using Avalonia.Controls;
using Avalonia.Input;
using Cellini.Client.AvlGui.Controls;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.Client.AvlGui.Tests.Controls;

public class MiddleClickTests
{
    [Fact]
    public Task MiddleClick_RunsCommandOnlyForTheMiddleButton() => Headless.Run(() =>
    {
        var calls = 0;
        var button = new Button { Content = "Entry", Width = 100, Height = 30 };
        MiddleClick.SetCommand(button, new RelayCommand(() => calls++));
        var window = Headless.Show(button, 200, 100);

        Headless.Click(button, MouseButton.Left);
        var callsAfterLeftClick = calls;
        Headless.Click(button, MouseButton.Middle);

        Assert.Equal(0, callsAfterLeftClick);
        Assert.Equal(1, calls);
        window.Close();
    });
}
