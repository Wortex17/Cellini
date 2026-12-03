using Cellini.Core.Assets;
using Cellini.Core.Imaging;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Desktop;

/// <summary>
/// The icons of desktop applications as assets of the AssetServer, one per distinct application, by GUID. Used by the <see cref="IDesktopShell"/> implementations.
/// </summary>
/// <remarks>
/// Each asset is defined when its application is first seen, with a loader that reads the icon on the first fetch and keeps it.
/// An application without an icon fails its fetches, as its asset exists. Holds the temporary handles; disposing it deletes the assets. Thread safe.
/// </remarks>
internal sealed class DesktopApplicationIcons : IDisposable
{
    public DesktopApplicationIcons(IAssetHost assetHost, ILogger logger)
    {
        _assetHost = assetHost;
        _logger = logger;
    }

    /// <param name="applicationKey">Names the application, eg. its program file, so applications opening several file types share one asset</param>
    /// <param name="readIcon">Reads the icon in the background; returns <c>null</c> if the application has none. Only called on the first fetch.</param>
    /// <returns>A reference to the icon asset of the application</returns>
    public AssetRef GetIcon(string applicationKey, Func<CancellationToken, Task<EncodedImage?>> readIcon)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (!_handles.TryGetValue(applicationKey, out var handle))
            {
                handle = _assetHost.Define(AssetSource.FromLoader(new IconLoader(applicationKey, readIcon)));
                _handles.Add(applicationKey, handle);
                _logger.LogDebug("Defined the icon asset {AssetId} of the application {ApplicationKey}", handle.Id, applicationKey);
            }
            return handle.Ref;
        }
    }

    public void Dispose()
    {
        List<AssetHandle> handles;
        lock (_lock)
        {
            _isDisposed = true;
            handles = [.. _handles.Values];
            _handles.Clear();
        }
        foreach (var handle in handles)
            handle.Dispose();
    }

    private readonly IAssetHost _assetHost;
    private readonly ILogger _logger;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, AssetHandle> _handles = new(StringComparer.OrdinalIgnoreCase);
    private bool _isDisposed;

    /// <summary>
    /// Reads the icon once, on the first fetch, and keeps it, or the failure, for later fetches
    /// </summary>
    private sealed class IconLoader(string applicationKey, Func<CancellationToken, Task<EncodedImage?>> readIcon) : IAssetLoader
    {
        public async ValueTask<object> LoadAsync(CancellationToken cancellationToken)
        {
            // Not cancelled by a single fetch, as the result is shared by all fetches
            Task<EncodedImage?> reading;
            lock (_lock)
                reading = _reading ??= readIcon(CancellationToken.None);
            return await reading.WaitAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"The application {applicationKey} has no icon.");
        }

        public void Dispose()
        {
        }

        private readonly Lock _lock = new();
        private Task<EncodedImage?>? _reading;
    }
}
