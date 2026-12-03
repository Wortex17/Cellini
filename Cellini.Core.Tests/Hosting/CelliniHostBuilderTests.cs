using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using Cellini.Core.Actions;
using Cellini.Core.Assets;
using Cellini.Core.Desktop;
using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;
using Cellini.Core.Hosting;
using Cellini.Core.Tests.Graph;
using Cellini.Core.Tests.VFS;
using Cellini.Core.VFS;
using Cellini.Core.VFS.Watching;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cellini.Core.Tests.Hosting;

public sealed class CelliniHostBuilderTests
{
    [Fact]
    public async Task Barebones_ComposesTheCoreServices()
    {
        // The plain mock file system cannot enumerate as the VFS does, TestFileSystem can
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddFile(TestFileSystem.NativePath("a/b.txt"), new MockFileData("12345"));
        var builder = CelliniHostBuilder.CreateBarebones([], NoShell);
        builder.Services.AddSingleton<IFileSystem>(fileSystem);

        using var host = builder.Build();
        var graph = host.Services.GetRequiredService<INodeGraph>();
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath("a/b.txt"), out var vfsPath));
        var (pin, result) = await graph.PinAndMaterializeAsync(VFSNodePaths.ToNodePath(vfsPath), FacetFilter.Of(FsFacetData.Facet));
        using var _ = pin;

        Assert.True(result.IsSuccess, result.IsSuccess ? null : $"{result.Error.Kind} {result.Error.Message}");
        Assert.Equal(5, ((FsFacetData)((ICNode)result.Node!).GetFNode(FsFacetData.Facet)!.Data).Size);
        Assert.Equal([FsFacetData.Facet], host.Services.GetRequiredService<IFacetProviderLocator>().Facets);
        Assert.IsType<VFSNodePathCasingResolver>(host.Services.GetRequiredService<INodePathCasingResolver>());
        Assert.Same(host.Services.GetRequiredService<IVirtualFileSystem>(), host.Services.GetRequiredService<IVirtualFileSystem>());
        Assert.Same(host.Services.GetRequiredService<IAssetHost>(), host.Services.GetRequiredService<IAssetProvider>());
    }

    [Fact]
    public void ServicesRegisteredBefore_ReplaceTheDefaults_AndBringTheirOwnFs()
    {
        var builder = CelliniHostBuilder.CreateBarebones([], NoShell);
        builder.Services.AddSingleton<IFileSystem>(new MockFileSystem());
        builder.Services.AddSingleton<ICanonicalNodeProvider>(new FakeCanonicalProvider());
        builder.Services.AddSingleton<IFacetProvider>(FakeFacetProvider.ForPaths("fs"));

        using var host = builder.Build();

        Assert.IsType<FakeCanonicalProvider>(host.Services.GetRequiredService<ICanonicalNodeProvider>());
        Assert.IsType<FakeFacetProvider>(Assert.Single(host.Services.GetServices<IFacetProvider>()));
        Assert.Equal("Root", host.Services.GetRequiredService<INodeGraph>().RootDisplayName);
    }

    [Fact]
    public void WatchOptionsRegisteredBefore_SetTheCapacityOfTheVFS()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("b"));
        var builder = CelliniHostBuilder.CreateBarebones([], NoShell);
        builder.Services.AddSingleton<IFileSystem>(fileSystem);
        builder.Services.AddSingleton(new VFSWatchOptions(MaxWatcherCount: 1));

        using var host = builder.Build();
        var vfs = host.Services.GetRequiredService<IVirtualFileSystem>();
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath("a"), out var a));
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath("b"), out var b));
        using var first = vfs.Subscribe(VFSWatchRequest.ForFolder(a, new VFSReason("test", "")), _ => { });
        using var second = vfs.Subscribe(VFSWatchRequest.ForFolder(b, new VFSReason("test", "")), _ => { });

        Assert.Equal(VFSWatchState.Dormant, second.State);
    }

    [Fact]
    public void WithoutDesktopShell_OffersBrowsingActionsOnly()
    {
        var builder = CelliniHostBuilder.CreateBarebones([], NoShell);

        using var host = builder.Build();

        Assert.Null(host.Services.GetService<IDesktopShell>());
        Assert.IsType<BrowsingNodeActionProvider>(Assert.Single(host.Services.GetServices<INodeActionProvider>()));
        Assert.NotNull(host.Services.GetRequiredService<INodeActionResolver>());
    }

    [Fact]
    public void WithDesktopShell_OffersItsActions()
    {
        // Only Windows and Linux have a desktop shell
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return;
        var builder = CelliniHostBuilder.CreateBarebones([]);

        using var host = builder.Build();

        Assert.NotNull(host.Services.GetService<IDesktopShell>());
        Assert.Contains(host.Services.GetServices<INodeActionProvider>(), provider => provider is DesktopShellNodeActionProvider);
    }

    [Fact]
    public async Task Modules_AreConfiguredWhenAdded_StartedInOrder_AndStoppedInReverse()
    {
        RecordingModule.Events.Clear();
        // Starting runs the cleanup of temporary sessions, which must not touch the real profile
        var builder = CelliniHostBuilder.CreateBarebones(["--cleanup-temp-sessions=0"], NoShell);

        builder.AddRuntimeModule<FirstModule>().AddRuntimeModule<SecondModule>().AddRuntimeModule<FirstModule>();
        Assert.Equal(["configure FirstModule", "configure SecondModule"], RecordingModule.Events);
        using var host = builder.Build();
        await host.StartAsync();
        await host.StopAsync();

        Assert.Equal(["configure FirstModule", "configure SecondModule", "start FirstModule", "start SecondModule", "stop SecondModule", "stop FirstModule"], RecordingModule.Events);
        Assert.Equal([typeof(FirstModule), typeof(SecondModule)], host.Services.GetRequiredService<IRuntimeModules>().Modules.Select(module => module.GetType()));
        Assert.Equal("added by FirstModule", host.Services.GetRequiredService<ModuleService>().Name);
    }

    [Fact]
    public void ModuleFailingToConfigure_FailsTheLaunch()
    {
        var builder = CelliniHostBuilder.CreateBarebones([], NoShell);

        Assert.Throws<InvalidOperationException>(() => builder.AddRuntimeModule<FailingToConfigureModule>());
    }

    [Fact]
    public async Task ModuleFailingToStart_FailsTheStart()
    {
        var builder = CelliniHostBuilder.CreateBarebones([], NoShell);
        builder.AddRuntimeModule<FailingToStartModule>();
        using var host = builder.Build();

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartAsync());
    }

    [Fact]
    public void AddingModulesAfterBuild_Throws()
    {
        var builder = CelliniHostBuilder.CreateBarebones([], NoShell);
        using var host = builder.Build();

        Assert.Throws<InvalidOperationException>(() => builder.AddRuntimeModule<FirstModule>());
        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public void InvalidLoggingOptions_DoNotStopTheLaunch()
    {
        var builder = CelliniHostBuilder.CreateBarebones(["--log-level", "loud", "--Logging:LogLevel:Cellini=Debug"], NoShell);

        using var host = builder.Build();

        Assert.NotNull(host.Services.GetRequiredService<INodeGraph>());
    }

    private static readonly CelliniHostSettings NoShell = new(IsDesktopShellEnabled: false);

    private sealed class ModuleService(string name)
    {
        public string Name { get; } = name;
    }

    private abstract class RecordingModule : ICelliniModule
    {
        public static List<string> Events { get; } = [];

        public virtual void Configure(IHostApplicationBuilder builder) => Events.Add($"configure {GetType().Name}");

        public Task StartAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            Events.Add($"start {GetType().Name}");
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Events.Add($"stop {GetType().Name}");
            return Task.CompletedTask;
        }
    }

    private sealed class FirstModule : RecordingModule
    {
        public override void Configure(IHostApplicationBuilder builder)
        {
            base.Configure(builder);
            builder.Services.AddSingleton(new ModuleService("added by FirstModule"));
        }
    }

    private sealed class SecondModule : RecordingModule;

    private sealed class FailingToConfigureModule : ICelliniModule
    {
        public void Configure(IHostApplicationBuilder builder) => throw new InvalidOperationException("Configure fails for the test");
    }

    private sealed class FailingToStartModule : ICelliniModule
    {
        public void Configure(IHostApplicationBuilder builder)
        {
        }

        public Task StartAsync(IServiceProvider services, CancellationToken cancellationToken) => throw new InvalidOperationException("Start fails for the test");
    }
}
