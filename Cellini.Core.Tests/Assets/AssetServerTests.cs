using Cellini.Core.Assets;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.Assets;

public sealed class AssetServerTests : IDisposable
{
    [Fact]
    public async Task Data_IsFetchedByGuidAndAlias()
    {
        var handle = _server.Define(AssetSource.FromData("icon"));
        Assert.True(_server.TryDefineAlias("test/icon", handle.Id, overrides: false, out _, out var error), error);

        var byId = await _server.FetchAsync(handle.Ref);
        var byAlias = await _server.FetchAsync(AssetRef.FromAlias("test/icon"));

        Assert.True(byId.TryGetDataAs<string>(out var data));
        Assert.Equal("icon", data);
        Assert.Equal((AssetFetchStatus.Found, handle.Id, "icon"), (byAlias.Status, byAlias.Id!.Value, (string)byAlias.Data!));
        Assert.True(_server.Contains(AssetRef.FromAlias("test/icon")));
    }

    [Fact]
    public async Task Missing_IsNotFound()
    {
        var result = await _server.FetchAsync(AssetRef.FromAlias("missing"));

        Assert.Equal(AssetFetchStatus.NotFound, result.Status);
        Assert.False(result.Exists);
        Assert.False(_server.Contains(AssetRef.FromId(Guid.NewGuid())));
    }

    [Fact]
    public async Task Loader_RunsOnFetchOnly_AndAFailureIsNoNotFound()
    {
        var loader = new TestLoader(() => "thumbnail");
        var failing = new TestLoader(() => throw new IOException("unreadable"));
        var handle = _server.Define(AssetSource.FromLoader(loader));
        var failingHandle = _server.Define(AssetSource.FromLoader(failing));

        Assert.True(_server.Contains(handle.Ref));
        Assert.Equal(0, loader.LoadCount);
        Assert.Equal("thumbnail", (await _server.FetchAsync(handle.Ref)).Data);
        Assert.Equal(1, loader.LoadCount);

        var failed = await _server.FetchAsync(failingHandle.Ref);
        Assert.Equal(AssetFetchStatus.Failed, failed.Status);
        Assert.True(failed.Exists);
        Assert.IsType<IOException>(failed.Error);
    }

    [Fact]
    public async Task Proxy_ReturnsNewDataPerFetch()
    {
        var count = 0;
        var handle = _server.Define(AssetSource.FromProxy(new TestProxy(() => new MemoryStream([(byte)++count]))));

        await using var first = (Stream)(await _server.FetchAsync(handle.Ref)).Data!;
        await using var second = (Stream)(await _server.FetchAsync(handle.Ref)).Data!;

        Assert.Equal((1, 2), (first.ReadByte(), second.ReadByte()));
    }

    [Fact]
    public async Task DisposingTheHandle_DeletesTheAssetWithItsAliases_AndDisposesTheLoader()
    {
        var loader = new TestLoader(() => "thumbnail");
        var handle = _server.Define(AssetSource.FromLoader(loader));
        Assert.True(_server.TryDefineAlias("video/thumbnail", handle.Id, overrides: false, out var aliasHandle, out _));

        handle.Dispose();

        Assert.True(loader.IsDisposed);
        Assert.False(handle.IsValid);
        Assert.False(aliasHandle.IsValid);
        Assert.Equal(AssetFetchStatus.NotFound, (await _server.FetchAsync(AssetRef.FromAlias("video/thumbnail"))).Status);
        Assert.False(_server.Delete(handle.Id));
    }

    [Fact]
    public void DeletingByGuid_InvalidatesTheHandle_SoDisposingItLaterDoesNothing()
    {
        var handle = _server.Define(AssetSource.FromData("a"));

        Assert.True(_server.Delete(handle.Id));
        handle.Dispose();

        Assert.False(handle.IsValid);
    }

    [Fact]
    public void ExistingAlias_FailsWithoutOverride()
    {
        var first = _server.Define(AssetSource.FromData("a"));
        var second = _server.Define(AssetSource.FromData("b"));
        Assert.True(_server.TryDefineAlias("x/icon", first.Id, overrides: false, out _, out _));

        Assert.False(_server.TryDefineAlias("x/icon", second.Id, overrides: false, out var handle, out var error));

        Assert.Null(handle);
        Assert.Contains("x/icon", error);
        Assert.False(_server.TryDefineAlias("y/icon", Guid.NewGuid(), overrides: false, out _, out _));
    }

    [Fact]
    public async Task Override_PointsTheAliasToTheNewAsset_AndTheOldHandleNoLongerRemovesIt()
    {
        var first = _server.Define(AssetSource.FromData("a"));
        var second = _server.Define(AssetSource.FromData("b"));
        Assert.True(_server.TryDefineAlias("x/icon", first.Id, overrides: false, out var oldHandle, out _));

        Assert.True(_server.TryDefineAlias("x/icon", second.Id, overrides: true, out var newHandle, out _));
        oldHandle.Dispose();
        // Deleting the first asset must not take the alias either, as it no longer points to it
        first.Dispose();

        Assert.False(oldHandle.IsValid);
        Assert.True(newHandle.IsValid);
        Assert.Equal("b", (await _server.FetchAsync(AssetRef.FromAlias("x/icon"))).Data);
    }

    [Fact]
    public void Override_OfTheSameAsset_IsANewRegistration()
    {
        var asset = _server.Define(AssetSource.FromData("a"));
        Assert.True(_server.TryDefineAlias("x/icon", asset.Id, overrides: false, out var oldHandle, out _));
        Assert.True(_server.TryDefineAlias("x/icon", asset.Id, overrides: true, out var newHandle, out _));

        oldHandle.Dispose();

        Assert.True(newHandle.IsValid);
        Assert.True(_server.Contains(AssetRef.FromAlias("x/icon")));
    }

    [Fact]
    public void DisposingTheAliasHandle_KeepsTheAsset()
    {
        var asset = _server.Define(AssetSource.FromData("a"));
        Assert.True(_server.TryDefineAlias("x/icon", asset.Id, overrides: false, out var aliasHandle, out _));

        aliasHandle.Dispose();

        Assert.False(_server.Contains(AssetRef.FromAlias("x/icon")));
        Assert.True(asset.IsValid);
    }

    [Fact]
    public void Permanent_StaysUntilDeleted_AndDisposingTheServerDisposesEveryLoader()
    {
        var loader = new TestLoader(() => "a");
        var id = _server.DefinePermanent(AssetSource.FromLoader(loader));
        Assert.True(_server.Contains(AssetRef.FromId(id)));

        _server.Dispose();

        Assert.True(loader.IsDisposed);
        Assert.False(_server.Contains(AssetRef.FromId(id)));
        Assert.Throws<ObjectDisposedException>(() => _server.Define(AssetSource.FromData("b")));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" padded")]
    public void InvalidAlias_Throws(string alias)
    {
        var asset = _server.Define(AssetSource.FromData("a"));

        Assert.Throws<ArgumentException>(() => _server.TryDefineAlias(alias, asset.Id, overrides: false, out _, out _));
    }

    public void Dispose() => _server.Dispose();

    private readonly AssetServer _server = new(NullLogger<AssetServer>.Instance);

    private sealed class TestLoader(Func<object> load) : IAssetLoader
    {
        public int LoadCount { get; private set; }

        public bool IsDisposed { get; private set; }

        public ValueTask<object> LoadAsync(CancellationToken cancellationToken)
        {
            LoadCount++;
            return ValueTask.FromResult(load());
        }

        public void Dispose() => IsDisposed = true;
    }

    private sealed class TestProxy(Func<object> fetch) : IAssetProxy
    {
        public ValueTask<object> FetchAsync(CancellationToken cancellationToken) => ValueTask.FromResult(fetch());

        public void Dispose()
        {
        }
    }
}
