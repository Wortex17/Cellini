using System.ComponentModel;
using Cellini.GUILib.Appearance;
using Cellini.GUILib.Preferences;
using Cellini.GUILib.Widgets.FolderContent;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.GUILib.Widgets.StatusBar;

/// <summary>
/// Summary of the folder content (item and selection count, loading state), the view mode and theme switches, and the settings menu.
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

    public bool IsThemeModeAuto
    {
        get => _appearance.ThemeMode == ThemeMode.Auto;
        set => SetThemeModeIfChecked(ThemeMode.Auto, value);
    }

    public bool IsThemeModeLight
    {
        get => _appearance.ThemeMode == ThemeMode.Light;
        set => SetThemeModeIfChecked(ThemeMode.Light, value);
    }

    public bool IsThemeModeDark
    {
        get => _appearance.ThemeMode == ThemeMode.Dark;
        set => SetThemeModeIfChecked(ThemeMode.Dark, value);
    }

    /// <summary>
    /// Clears all <see cref="IUserPreferences"/>, ie. resets the theme and any other stored GUI setting to its default
    /// </summary>
    public IRelayCommand ClearPreferencesCommand { get; }

    public StatusBarViewModel(FolderContentViewModel content, AppearanceSettings appearance, IUserPreferences preferences)
    {
        _content = content;
        _appearance = appearance;
        ClearPreferencesCommand = new RelayCommand(preferences.Clear);
        content.PropertyChanged += HandleContentPropertyChanged;
        content.Items.CollectionChanged += HandleItemsChanged;
        appearance.PropertyChanged += HandleAppearancePropertyChanged;
    }

    public void Dispose()
    {
        _content.PropertyChanged -= HandleContentPropertyChanged;
        _content.Items.CollectionChanged -= HandleItemsChanged;
        _appearance.PropertyChanged -= HandleAppearancePropertyChanged;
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

    /// <summary>
    /// Radio buttons also report being unchecked; only the checked one decides the mode
    /// </summary>
    private void SetThemeModeIfChecked(ThemeMode themeMode, bool isChecked)
    {
        if (isChecked)
            _appearance.ThemeMode = themeMode;
    }

    private void HandleAppearancePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppearanceSettings.ThemeMode))
            return;
        OnPropertyChanged(nameof(IsThemeModeAuto));
        OnPropertyChanged(nameof(IsThemeModeLight));
        OnPropertyChanged(nameof(IsThemeModeDark));
    }

    private readonly FolderContentViewModel _content;
    private readonly AppearanceSettings _appearance;
}
