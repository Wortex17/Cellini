using System.ComponentModel;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Widgets.ChoiceMenu;
using Cellini.GUILib.Widgets.FolderContent;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.GUILib.Widgets.StatusBar;

/// <summary>
/// Summary of the folder content (item and selection count, loading state), the view mode switch, the theme menu and the settings menu.
/// </summary>
public sealed class StatusBarViewModel : ObservableObject, IDisposable
{
    /// <summary>
    /// Empty while an error page is shown, as there is no folder to count
    /// </summary>
    public string ItemCountText => _content.HasErrorPage ? "" : FormatCount(_content.Items.Count);

    public string SelectedCountText => _content.SelectedCount > 0 ? $"{FormatCount(_content.SelectedCount)} selected" : "";

    public bool IsLoading => _content.IsLoading;

    public bool IsDetailsView
    {
        get => _content.IsDetailsView;
        set => _content.IsDetailsView = value;
    }

    public bool IsIconsView
    {
        get => _content.IsIconsView;
        set => _content.IsIconsView = value;
    }

    /// <summary>
    /// Picks auto, light or dark theme; follows the <see cref="AppearanceSettings"/>
    /// </summary>
    public ChoiceMenuViewModel ThemeModeMenu { get; }

    /// <summary>
    /// Clears all <see cref="IUserPreferences"/>, ie. resets the theme and any other stored GUI setting to its default
    /// </summary>
    public IRelayCommand ClearPreferencesCommand { get; }

    public StatusBarViewModel(FolderContentViewModel content, AppearanceSettings appearance, IUserPreferences preferences)
    {
        _content = content;
        _appearance = appearance;
        ClearPreferencesCommand = new RelayCommand(preferences.Clear);
        ThemeModeMenu = new ChoiceMenuViewModel("Theme",
            [
                new ChoiceMenuOptionViewModel(ThemeMode.Auto, "Follow system", "ThemeLightDark"),
                new ChoiceMenuOptionViewModel(ThemeMode.Light, "Light", "WhiteBalanceSunny"),
                new ChoiceMenuOptionViewModel(ThemeMode.Dark, "Dark", "WeatherNight"),
            ],
            appearance.ThemeMode);
        ThemeModeMenu.SelectedOptionChanged += HandleThemeModeMenuChanged;
        content.PropertyChanged += HandleContentPropertyChanged;
        content.Items.CollectionChanged += HandleItemsChanged;
        appearance.PropertyChanged += HandleAppearancePropertyChanged;
    }

    public void Dispose()
    {
        _content.PropertyChanged -= HandleContentPropertyChanged;
        _content.Items.CollectionChanged -= HandleItemsChanged;
        _appearance.PropertyChanged -= HandleAppearancePropertyChanged;
        ThemeModeMenu.SelectedOptionChanged -= HandleThemeModeMenuChanged;
    }

    private static string FormatCount(int count) => count == 1 ? "1 item" : $"{count} items";

    private void HandleItemsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ItemCountText));
    }

    private void HandleContentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(FolderContentViewModel.SelectedCount):
                OnPropertyChanged(nameof(SelectedCountText));
                break;
            case nameof(FolderContentViewModel.IsLoading):
                OnPropertyChanged(nameof(IsLoading));
                break;
            case nameof(FolderContentViewModel.HasErrorPage):
                OnPropertyChanged(nameof(ItemCountText));
                break;
            case nameof(FolderContentViewModel.ViewMode):
                OnPropertyChanged(nameof(IsDetailsView));
                OnPropertyChanged(nameof(IsIconsView));
                break;
        }
    }

    private void HandleThemeModeMenuChanged(object? sender, EventArgs e)
    {
        _appearance.ThemeMode = (ThemeMode)ThemeModeMenu.SelectedOption.Value;
    }

    private void HandleAppearancePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppearanceSettings.ThemeMode))
            ThemeModeMenu.SelectValue(_appearance.ThemeMode);
    }

    private readonly FolderContentViewModel _content;
    private readonly AppearanceSettings _appearance;
}
