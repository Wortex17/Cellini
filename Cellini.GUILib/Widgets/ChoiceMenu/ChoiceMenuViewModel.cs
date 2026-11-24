using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.GUILib.Widgets.ChoiceMenu;

/// <summary>
/// A compact choice of one option out of a few, eg. the theme mode:
/// a button showing the selected option's icon, opening a menu of all options.
/// </summary>
/// <remarks>
/// Holds no state of its own beyond the selection: the owner applies <see cref="SelectedOptionChanged"/> to its model,
/// and mirrors model changes back with <see cref="SelectValue"/>.
/// </remarks>
public sealed class ChoiceMenuViewModel : ObservableObject
{
    /// <summary>
    /// What is chosen, eg. "Theme". Shown in the tool tip.
    /// </summary>
    public string Title { get; }

    public IReadOnlyList<ChoiceMenuOptionViewModel> Options { get; }

    public ChoiceMenuOptionViewModel SelectedOption => _selectedOption;

    public string ToolTip => $"{Title}: {SelectedOption.Label}";

    /// <summary>
    /// Raised after <see cref="SelectedOption"/> changed
    /// </summary>
    public event EventHandler? SelectedOptionChanged;

    /// <param name="options">At least one option, in menu order. Each option may only be used by one menu.</param>
    /// <param name="selectedValue">Value of the initially selected option; the first option is selected if none matches</param>
    public ChoiceMenuViewModel(string title, IReadOnlyList<ChoiceMenuOptionViewModel> options, object selectedValue)
    {
        if (options.Count == 0)
            throw new ArgumentException($"A {nameof(ChoiceMenuViewModel)} needs at least one option.", nameof(options));
        Title = title;
        Options = options;
        foreach (var option in options)
            option.AttachTo(this);
        _selectedOption = FindOption(selectedValue) ?? options[0];
        _selectedOption.IsSelected = true;
    }

    /// <summary>
    /// Selects the option of <paramref name="value"/>; does nothing if there is none, or it is already selected
    /// </summary>
    public void SelectValue(object value)
    {
        if (FindOption(value) is not { } option || option == _selectedOption)
            return;

        _selectedOption.IsSelected = false;
        _selectedOption = option;
        option.IsSelected = true;
        OnPropertyChanged(nameof(SelectedOption));
        OnPropertyChanged(nameof(ToolTip));
        SelectedOptionChanged?.Invoke(this, EventArgs.Empty);
    }

    private ChoiceMenuOptionViewModel? FindOption(object value) => Options.FirstOrDefault(option => option.Value.Equals(value));

    private ChoiceMenuOptionViewModel _selectedOption;
}
