using Cellini.GUILib.Widgets.ChoiceMenu;

namespace Cellini.GUILib.Tests.Widgets;

public class ChoiceMenuViewModelTests
{
    [Fact]
    public void SelectCommand_SelectsItsOptionAndNotifies()
    {
        var menu = CreateMenu(selectedValue: "a");
        var changeCount = 0;
        menu.SelectedOptionChanged += (_, _) => changeCount++;

        menu.Options[2].SelectCommand.Execute(null);

        Assert.Equal(1, changeCount);
        Assert.Equal("c", menu.SelectedOption.Value);
        Assert.Equal([false, false, true], menu.Options.Select(option => option.IsSelected));
        Assert.Equal("Letter: C", menu.ToolTip);
    }

    [Fact]
    public void SelectValue_IgnoresUnknownValueAndSameValue()
    {
        var menu = CreateMenu(selectedValue: "b");
        var changeCount = 0;
        menu.SelectedOptionChanged += (_, _) => changeCount++;

        menu.SelectValue("unknown");
        menu.SelectValue("b");

        Assert.Equal(0, changeCount);
        Assert.Equal("b", menu.SelectedOption.Value);
    }

    [Fact]
    public void Constructor_SelectsFirstOptionForUnknownValue()
    {
        var menu = CreateMenu(selectedValue: "unknown");

        Assert.Equal("a", menu.SelectedOption.Value);
        Assert.True(menu.Options[0].IsSelected);
    }

    private static ChoiceMenuViewModel CreateMenu(string selectedValue)
        => new("Letter",
            [
                new ChoiceMenuOptionViewModel("a", "A", "AlphaA"),
                new ChoiceMenuOptionViewModel("b", "B", "AlphaB"),
                new ChoiceMenuOptionViewModel("c", "C", "AlphaC"),
            ],
            selectedValue);
}
