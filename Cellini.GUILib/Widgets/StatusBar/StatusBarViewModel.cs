using System.ComponentModel;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Widgets.ChoiceMenu;
using Cellini.GUILib.Widgets.FolderContent;
using Cellini.GUILib.Widgets.NodeActions;
using Cellini.GUILib.Widgets.SessionMenu;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.GUILib.Widgets.StatusBar;

/// <summary>
/// Summary of the folder content (item and selection count, loading state), the selection's actions, the view mode switch, the theme menu and the settings menu,
/// which also holds the window and session entries.
/// </summary>
public sealed class StatusBarViewModel : ObservableObject, IDisposable
{
    /// <summary>
    /// Empty while an error page is shown, as there is no folder to count
    /// </summary>
    public string ItemCountText => _content.HasErrorPage ? "" : FormatCount(_content.Items.Count);

    public string SelectedCountText => _content.SelectedCount > 0 ? $"{FormatCount(_content.SelectedCount)} selected" : "";

    public bool IsLoading => _content.IsLoading;

    /// <summary>
    /// The actions of the selection: its default action as button, all of them as menu, like a fixed place for the selection's context menu
    /// </summary>
    public NodeActionsViewModel SelectionActions => _content.SelectionActions;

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
    /// Clears the given <see cref="IUserPreferences"/>, ie. resets the theme and any other stored GUI setting to its default
    /// </summary>
    public IRelayCommand ClearPreferencesCommand { get; }

    /// <summary>
    /// New window and session entries of the settings menu; <c>null</c> if the client hosts no sessions, eg. a single offscreen window
    /// </summary>
    public SessionMenuViewModel? SessionMenu { get; }

    public bool HasSessionMenu => SessionMenu is not null;

    /// <param name="clearablePreferences">The preferences <see cref="ClearPreferencesCommand"/> clears, eg. the app's and the session's</param>
    public StatusBarViewModel(FolderContentViewModel content, AppearanceSettings appearance, IReadOnlyList<IUserPreferences> clearablePreferences, SessionMenuViewModel? sessionMenu = null)
    {
        _content = content;
        _appearance = appearance;
        SessionMenu = sessionMenu;
        ClearPreferencesCommand = new RelayCommand(() =>
        {
            foreach (var preferences in clearablePreferences)
                preferences.Clear();
        });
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
