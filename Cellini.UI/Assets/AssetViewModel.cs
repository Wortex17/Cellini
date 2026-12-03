using Cellini.Core.Assets;
using Cellini.UI.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.UI.Assets;

/// <summary>
/// An asset for a view, eg. the icon of an application: fetched through <see cref="IAssetProvider"/> when created, and shown once its data arrives.
/// </summary>
/// <remarks>
/// <see cref="Data"/> is set on the UI thread, at once if the asset was ready, eg. data or a loaded icon, so nothing flickers. It stays <c>null</c> if the asset is
/// missing or failed to load; the AssetServer logs failures. What the data is, eg. an <see cref="Core.Imaging.EncodedImage"/>, is up to the asset; views convert it.
/// </remarks>
public sealed class AssetViewModel : ObservableObject
{
    public AssetRef Ref { get; }

    /// <returns>The fetched data, eg. an <see cref="Core.Imaging.EncodedImage"/>; <c>null</c> until it arrives, or if it does not</returns>
    public object? Data
    {
        get => _data;
        private set
        {
            if (SetProperty(ref _data, value))
                OnPropertyChanged(nameof(HasData));
        }
    }

    public bool HasData => Data is not null;

    /// <param name="logger"><c>null</c> to log nothing</param>
    public AssetViewModel(AssetRef reference, IAssetProvider assetProvider, IUIDispatcher dispatcher, ILogger? logger = null)
    {
        Ref = reference;
        _ = FetchAsync(assetProvider, dispatcher, logger ?? NullLogger.Instance);
    }

    private async Task FetchAsync(IAssetProvider assetProvider, IUIDispatcher dispatcher, ILogger logger)
    {
        try
        {
            var fetching = assetProvider.FetchAsync(Ref);
            if (fetching.IsCompletedSuccessfully && dispatcher.CheckAccess())
            {
                // Ready, eg. a static asset or a loaded icon: shown right away
                Data = fetching.Result.Status == AssetFetchStatus.Found ? fetching.Result.Data : null;
                return;
            }
            var result = await fetching.ConfigureAwait(false);
            if (result.Status == AssetFetchStatus.Found)
                dispatcher.RunOrPost(() => Data = result.Data);
            else
                logger.LogTrace("The asset {AssetRef} for a view is {Status}", Ref, result.Status);
        }
        catch (Exception exception)
        {
            // Nothing awaits this fetch, so the view just shows no data
            logger.LogWarning(exception, "Could not fetch the asset {AssetRef} for a view", Ref);
        }
    }

    private object? _data;
}
