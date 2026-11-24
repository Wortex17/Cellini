using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.GUILib.Widgets.ChoiceSwitch;

/// <summary>
/// A compact choice of one option out of a few, eg. the theme mode.
/// Clicking it selects the next option, wrapping around; all options are also offered as a list.
/// </summary>
/// <remarks>
/// Holds no state of its own beyond the selection: the owner applies <see cref="SelectedOptionChanged"/> to its model,
/// and mirrors model changes back with <see cref="SelectValue"/>.
/// </remarks>
public sealed class ChoiceSwitchViewModel : ObservableObject
{
    /// <summary>
    /// What is chosen, eg. "Theme". Heads the option list and the tool tip.
    /// </summary>
    public string Title { get; }

    public IReadOnlyList<ChoiceSwitchOptionViewModel> Options { get; }

    /// <summary>
    /// Never <c>null</c>; setting <c>null</c>, eg. by a list view while it resets, is ignored
    /// </summary>
    public ChoiceSwitchOptionViewModel? SelectedOption
    {
        get => _selectedOption;
        set
        {
            if (value is null || !Options.Contains(value) || !SetProperty(ref _selectedOption, value))
                return;
            foreach (var option in Options)
                option.IsSelected = option == value;
            OnPropertyChanged(nameof(ToolTip));
            SelectedOptionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string ToolTip => $"{Title}: {SelectedOption!.Label}";

    /// <summary>
    /// Selects the option after the selected one, or the first after the last
    /// </summary>
    public IRelayCommand SelectNextCommand { get; }

    /// <summary>
    /// Raised after <see cref="SelectedOption"/> changed, also when changed via <see cref="SelectValue"/>
    /// </summary>
    public event EventHandler? SelectedOptionChanged;

    /// <param name="options">At least one option; their order is the order of cycling through them</param>
    /// <param name="selectedValue">Value of the initially selected option</param>
    public ChoiceSwitchViewModel(string title, IReadOnlyList<ChoiceSwitchOptionViewModel> options, object selectedValue)
    {
        if (options.Count == 0)
            throw new ArgumentException($"A {nameof(ChoiceSwitchViewModel)} needs at least one option.", nameof(options));
        Title = title;
        Options = options;
        SelectNextCommand = new RelayCommand(SelectNext);
        SelectedOption = FindOption(selectedValue) ?? options[0];
    }

    /// <summary>
    /// Selects the option of <paramref name="value"/>; does nothing if there is none
    /// </summary>
    public void SelectValue(object value)
    {
        if (FindOption(value) is { } option)
            SelectedOption = option;
    }

    private ChoiceSwitchOptionViewModel? FindOption(object value) => Options.FirstOrDefault(option => option.Value.Equals(value));

    private void SelectNext()
    {
        var index = _selectedOption is null ? -1 : IndexOf(_selectedOption);
        SelectedOption = Options[(index + 1) % Options.Count];
    }

    private int IndexOf(ChoiceSwitchOptionViewModel option)
    {
        for (var index = 0; index < Options.Count; index++)
        {
            if (Options[index] == option)
                return index;
        }
        return -1;
    }

    private ChoiceSwitchOptionViewModel? _selectedOption;
}
