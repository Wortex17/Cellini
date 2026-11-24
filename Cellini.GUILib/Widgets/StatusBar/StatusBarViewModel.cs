using System.ComponentModel;
using Cellini.GUILib.Widgets.FolderContent;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cellini.GUILib.Widgets.StatusBar;

/// <summary>
/// Summary of the folder content: item and selection count, loading state and the view mode switch.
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

    public StatusBarViewModel(FolderContentViewModel content)
    {
        _content = content;
        content.PropertyChanged += HandleContentPropertyChanged;
        content.Items.CollectionChanged += HandleItemsChanged;
    }

    public void Dispose()
    {
        _content.PropertyChanged -= HandleContentPropertyChanged;
        _content.Items.CollectionChanged -= HandleItemsChanged;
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

    private readonly FolderContentViewModel _content;
}
