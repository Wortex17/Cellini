using Cellini.GUILib.Widgets.ChoiceSwitch;

namespace Cellini.GUILib.Tests.Widgets;

public class ChoiceSwitchViewModelTests
{
    [Fact]
    public void SelectNextCommand_CyclesThroughOptionsAndWraps()
    {
        var choice = CreateChoice(selectedValue: "b");
        var selectedValues = new List<object>();
        choice.SelectedOptionChanged += (_, _) => selectedValues.Add(choice.SelectedOption!.Value);

        choice.SelectNextCommand.Execute(null);
        choice.SelectNextCommand.Execute(null);
        choice.SelectNextCommand.Execute(null);

        Assert.Equal(["c", "a", "b"], selectedValues);
        Assert.Equal([false, true, false], choice.Options.Select(option => option.IsSelected));
    }

    [Fact]
    public void SelectValue_IgnoresUnknownValueAndSameValue()
    {
        var choice = CreateChoice(selectedValue: "a");
        var changeCount = 0;
        choice.SelectedOptionChanged += (_, _) => changeCount++;

        choice.SelectValue("unknown");
        choice.SelectValue("a");

        Assert.Equal(0, changeCount);
        Assert.Equal("a", choice.SelectedOption!.Value);
    }

    [Fact]
    public void SelectedOption_IgnoresNull()
    {
        var choice = CreateChoice(selectedValue: "c");

        choice.SelectedOption = null;

        Assert.Equal("c", choice.SelectedOption!.Value);
        Assert.Equal("Letter: C", choice.ToolTip);
    }

    private static ChoiceSwitchViewModel CreateChoice(string selectedValue)
        => new("Letter",
            [
                new ChoiceSwitchOptionViewModel("a", "A", "AlphaA"),
                new ChoiceSwitchOptionViewModel("b", "B", "AlphaB"),
                new ChoiceSwitchOptionViewModel("c", "C", "AlphaC"),
            ],
            selectedValue);
}
