using Cellini.Core.Assets;
using Cellini.UI.Assets;
using Cellini.UI.Tests.Threading;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.UI.Tests.Assets;

public sealed class AssetViewModelTests : IDisposable
{
    [Fact]
    public async Task LoadedData_ArrivesOnTheUIThread()
    {
        var loading = new TaskCompletionSource<object>();
        using var asset = _assets.Define(AssetSource.FromLoader(new TestLoader(loading.Task)));
        var dispatcher = new QueueingDispatcher { HasAccess = true };
        var changed = new List<string?>();

        var viewModel = new AssetViewModel(asset.Ref, _assets, dispatcher);
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(viewModel.HasData);

        // Completes on another thread, so the data is posted
        dispatcher.HasAccess = false;
        await Task.Run(() => loading.SetResult("icon"));
        await WaitUntilAsync(() => dispatcher.HasQueued);
        Assert.Null(viewModel.Data);
        dispatcher.RunQueued();

        Assert.Equal("icon", viewModel.Data);
        Assert.Equal([nameof(AssetViewModel.Data), nameof(AssetViewModel.HasData)], changed);
    }

    [Fact]
    public async Task FailedLoader_ShowsNoData()
    {
        using var asset = _assets.Define(AssetSource.FromLoader(new TestLoader(Task.FromException<object>(new IOException("unreadable")))));
        var dispatcher = new QueueingDispatcher { HasAccess = true };

        var viewModel = new AssetViewModel(asset.Ref, _assets, dispatcher);
        await Task.Yield();
        dispatcher.RunQueued();

        Assert.False(viewModel.HasData);
    }

    public void Dispose() => _assets.Dispose();

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++)
            await Task.Delay(10);
        Assert.True(condition());
    }

    private readonly AssetServer _assets = new(NullLogger<AssetServer>.Instance);

    private sealed class TestLoader(Task<object> loading) : IAssetLoader
    {
        public ValueTask<object> LoadAsync(CancellationToken cancellationToken) => new(loading);

        public void Dispose()
        {
        }
    }
}
