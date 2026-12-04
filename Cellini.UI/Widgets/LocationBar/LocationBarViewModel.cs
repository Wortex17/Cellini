using System.Collections.ObjectModel;
using Cellini.Core.Assets;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.UI.Assets;
using Cellini.UI.Nodes;
using Cellini.UI.Sessions;
using Cellini.UI.Threading;
using Cellini.UI.Widgets.NodeActions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Cellini.UI.Widgets.LocationBar;

/// <summary>
/// Navigation buttons plus an address field showing the location as breadcrumbs, which turns into a text field for typing a path.
/// The back and forward buttons also offer their history entries as menus.
/// </summary>
public sealed class LocationBarViewModel : ObservableObject, IDisposable
{
    public ObservableCollection<BreadcrumbViewModel> Breadcrumbs { get; } = [];

    /// <summary>
    /// The back history, the nearest entry first. Only filled by <see cref="RefreshHistoryItems"/>, eg. when the menu opens.
    /// </summary>
    public ObservableCollection<HistoryMenuItemViewModel> BackHistoryItems { get; } = [];

    /// <summary>
    /// The forward history, the nearest entry first. Only filled by <see cref="RefreshHistoryItems"/>, eg. when the menu opens.
    /// </summary>
    public ObservableCollection<HistoryMenuItemViewModel> ForwardHistoryItems { get; } = [];

    /// <returns>Whether the address is shown as editable text instead of breadcrumbs</returns>
    public bool IsEditing
    {
        get => _isEditing;
        private set => SetProperty(ref _isEditing, value);
    }

    public string EditText
    {
        get => _editText;
        set
        {
            if (SetProperty(ref _editText, value))
                InputError = null;
        }
    }

    /// <returns>Why the typed text could not be used as address, <c>null</c> if it is fine</returns>
    public string? InputError
    {
        get => _inputError;
        private set
        {
            if (SetProperty(ref _inputError, value))
                OnPropertyChanged(nameof(HasInputError));
        }
    }

    public bool HasInputError => InputError is not null;

    public IAsyncRelayCommand GoBackCommand { get; }

    public IAsyncRelayCommand GoForwardCommand { get; }

    public IAsyncRelayCommand GoUpCommand { get; }

    public IAsyncRelayCommand RefreshCommand { get; }

    /// <summary>
    /// The actions of the location, shown as menu next to the address; <c>null</c> to show none
    /// </summary>
    public NodeActionsViewModel? LocationActions { get; }

    public bool HasLocationActions => LocationActions is not null;

    public IRelayCommand BeginEditCommand { get; }

    public IRelayCommand CancelEditCommand { get; }

    public IAsyncRelayCommand SubmitEditCommand { get; }

    /// <param name="casingResolver">Looks up the actual casing of typed addresses before navigating, as the graph is strict about casing</param>
    /// <param name="sessionCommands">Opens history entries in new windows; <c>null</c> if the client hosts no windows</param>
    /// <param name="locationActions">The actions of the location, owned by the caller; <c>null</c> to show none</param>
    /// <param name="assetProvider">Fetches the icons of Facets for the breadcrumbs</param>
    public LocationBarViewModel(INodeGraphBrowser browser, INodePathCasingResolver casingResolver, IAssetProvider assetProvider, IUIDispatcher dispatcher,
        ILogger<LocationBarViewModel> logger, IWindowSessionCommands? sessionCommands = null, NodeActionsViewModel? locationActions = null)
    {
        LocationActions = locationActions;
        _assetProvider = assetProvider;
        _browser = browser;
        _casingResolver = casingResolver;
        _sessionCommands = sessionCommands;
        _logger = logger;
        _dispatcher = dispatcher;

        const AsyncRelayCommandOptions options = AsyncRelayCommandOptions.AllowConcurrentExecutions;
        GoBackCommand = new AsyncRelayCommand(() => browser.GoBackAsync(), () => browser.CanGoBack, options);
        GoForwardCommand = new AsyncRelayCommand(() => browser.GoForwardAsync(), () => browser.CanGoForward, options);
        GoUpCommand = new AsyncRelayCommand(browser.GoUpAsync, () => browser.CanGoUp, options);
        RefreshCommand = new AsyncRelayCommand(browser.RefreshAsync, () => browser.LocationPath is not null, options);
        BeginEditCommand = new RelayCommand(BeginEdit);
        CancelEditCommand = new RelayCommand(CancelEdit);
        SubmitEditCommand = new AsyncRelayCommand(SubmitEditAsync, options);

        browser.LocationChanged += HandleLocationChanged;
        UpdateFromLocation();
    }

    public void Dispose()
    {
        _browser.LocationChanged -= HandleLocationChanged;
    }

    /// <summary>
    /// Fills <see cref="BackHistoryItems"/> and <see cref="ForwardHistoryItems"/> with the history as it is now
    /// </summary>
    /// <remarks>The entries go back or forward by their distance, so refresh again once the history changed.</remarks>
    public void RefreshHistoryItems()
    {
        BackHistoryItems.Clear();
        ForwardHistoryItems.Clear();
        if (_browser.CaptureHistory() is not { } history)
            return;

        for (var index = 0; index < history.Back.Count; index++)
        {
            var steps = index + 1;
            BackHistoryItems.Add(CreateHistoryItem(history.Back[index], () => _browser.GoBackAsync(steps), () => history.MoveBack(steps)));
        }
        for (var index = 0; index < history.Forward.Count; index++)
        {
            var steps = index + 1;
            ForwardHistoryItems.Add(CreateHistoryItem(history.Forward[index], () => _browser.GoForwardAsync(steps), () => history.MoveForward(steps)));
        }
    }

    private HistoryMenuItemViewModel CreateHistoryItem(NodePath path, Func<Task> navigate, Func<NavigationHistory> moveHistory)
    {
        Action? openInNewWindow = null;
        if (_sessionCommands is { } sessionCommands)
        {
            openInNewWindow = () =>
            {
                _logger.LogDebug("Opening the history entry {Path} in a new window", path);
                sessionCommands.OpenNewWindow(moveHistory());
            };
        }
        return new HistoryMenuItemViewModel(NodeLabels.GetLabel(path, _browser.Graph), path, navigate, openInNewWindow);
    }

    private void BeginEdit()
    {
        EditText = _browser.LocationPath?.ToString() ?? "";
        IsEditing = true;
    }

    private void CancelEdit()
    {
        IsEditing = false;
        InputError = null;
    }

    private async Task SubmitEditAsync()
    {
        var text = EditText.Trim();
        if (text.Length == 0)
        {
            CancelEdit();
            return;
        }

        // Accept node paths as well as VFS and native paths pasted from elsewhere
        if (!VFSNodePaths.TryParseAddress(text, out var path, out var error))
        {
            InputError = error;
            _logger.LogWarning("Could not navigate to the typed address {Address}: {ErrorMessage}", text, InputError);
            return;
        }

        IsEditing = false;
        path = await _casingResolver.ResolveCasingAsync(path);
        _logger.LogDebug("Navigating to the typed address {Address} as {Path}", text, path);
        await _browser.NavigateAsync(path);
    }

    private void HandleLocationChanged(object? sender, EventArgs e) => _dispatcher.RunOrPost(UpdateFromLocation);

    private void UpdateFromLocation()
    {
        GoBackCommand.NotifyCanExecuteChanged();
        GoForwardCommand.NotifyCanExecuteChanged();
        GoUpCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();

        Breadcrumbs.Clear();
        if (_browser.LocationPath is not { } locationPath)
            return;

        var graph = _browser.Graph;
        for (var stepCount = 1; stepCount <= locationPath.Steps.Length; stepCount++)
        {
            var crumbPath = locationPath.GetSelfOrPrefix(stepCount);
            // Only the step that switches to a Facet shows its icon, not every step of its private tree
            var icon = crumbPath.Steps[^1].FacetSwitch is not null && crumbPath.Facet is { } facet && graph.GetFacetIcon(facet) is { } iconRef
                ? new AssetViewModel(iconRef, _assetProvider, _dispatcher, _logger)
                : null;
            Breadcrumbs.Add(new BreadcrumbViewModel(NodeLabels.GetLabel(crumbPath, graph), crumbPath, isFirst: stepCount == 1, _browser.NavigateAsync, icon));
        }
    }

    private readonly INodeGraphBrowser _browser;
    private readonly INodePathCasingResolver _casingResolver;
    private readonly IAssetProvider _assetProvider;
    private readonly IWindowSessionCommands? _sessionCommands;
    private readonly IUIDispatcher _dispatcher;
    private readonly ILogger<LocationBarViewModel> _logger;
    private bool _isEditing;
    private string _editText = "";
    private string? _inputError;
}
