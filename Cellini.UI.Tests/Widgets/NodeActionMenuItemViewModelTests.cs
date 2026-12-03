using Cellini.Core.Actions;
using Cellini.Core.Assets;
using Cellini.Core.Imaging;
using Cellini.UI.Assets;
using Cellini.UI.Tests.Threading;
using Cellini.UI.Widgets.NodeActions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.UI.Tests.Widgets;

public sealed class NodeActionMenuItemViewModelTests : IDisposable
{
    [Fact]
    public void Target_SplitsLabelBeforeItsName_AndShowsItsIconAtOnce()
    {
        var icon = PngEncoder.EncodeBgra(1, 1, [0, 0, 0, 255]);
        using var asset = _assets.Define(AssetSource.FromData(icon));

        var item = new NodeActionMenuItemViewModel("Open with VLC media player", null, null, true, null, new NodeActionTarget("VLC media player", asset.Ref), FetchAsset);

        Assert.Equal("Open with", item.LabelBeforeTarget);
        Assert.Equal("VLC media player", item.TargetName);
        Assert.True(item.HasTargetIcon);
        Assert.Same(icon, item.TargetIcon!.Data);
    }

    [Fact]
    public void TargetNotEndingLabel_ShowsWholeLabel()
    {
        using var asset = _assets.Define(AssetSource.FromData(PngEncoder.EncodeBgra(1, 1, [0, 0, 0, 255])));

        var item = new NodeActionMenuItemViewModel("Open", null, null, true, null, new NodeActionTarget("VLC media player", asset.Ref), FetchAsset);

        Assert.Equal("Open", item.LabelBeforeTarget);
        Assert.False(item.HasTarget);
        Assert.False(item.HasTargetIcon);
    }

    [Fact]
    public void IconAsset_ReplacesTheIconName()
    {
        using var asset = _assets.Define(AssetSource.FromData(new SymbolicIcon("FolderZipOutline")));
        var action = new NodeAction("browse", "Browse as archive", [], (_, _) => Task.CompletedTask) { IconName = "FolderOpenOutline", Icon = asset.Ref };

        var item = NodeActionMenuItemViewModel.FromAction(action, null, FetchAsset);
        var withoutFetching = NodeActionMenuItemViewModel.FromAction(action, null);

        Assert.True(item.HasIconAsset);
        Assert.False(item.HasIcon);
        Assert.Equal(new SymbolicIcon("FolderZipOutline"), item.IconAsset!.Data);
        Assert.True(withoutFetching.HasIcon);
    }

    [Fact]
    public async Task MissingIcon_ShowsNoData()
    {
        var item = new NodeActionMenuItemViewModel("Open with Editor", null, null, true, null, new NodeActionTarget("Editor", AssetRef.FromAlias("missing")), FetchAsset);
        await Task.Yield();

        Assert.True(item.HasTargetIcon);
        Assert.False(item.TargetIcon!.HasData);
    }

    public void Dispose() => _assets.Dispose();

    private AssetViewModel FetchAsset(AssetRef reference) => new(reference, _assets, _dispatcher);

    private readonly AssetServer _assets = new(NullLogger<AssetServer>.Instance);
    private readonly QueueingDispatcher _dispatcher = new() { HasAccess = true };
}
