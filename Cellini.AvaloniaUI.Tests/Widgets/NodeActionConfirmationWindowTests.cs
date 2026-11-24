using Avalonia.Controls;
using Avalonia.Input;
using Cellini.AvaloniaUI.Widgets;
using Cellini.Core.Actions;
using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using Cellini.Core.Store;
using Cellini.GUILib.Widgets.NodeActions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.AvaloniaUI.Tests.Widgets;

public class NodeActionConfirmationWindowTests
{
    [Fact]
    public Task ClickingEntry_RunsItAloneAndAcceptRunsTheRest() => Headless.Run(async () =>
    {
        var runs = new List<string>();
        var presenterOwner = Headless.Show(new Panel());
        var runner = new NodeActionRunner(new WindowPresenter(presenterOwner), NullLogger<NodeActionRunner>.Instance);
        var action = await CreateActionAsync(runs, "a", "b", "c");

        var running = runner.RunAsync([action]);
        Assert.True(await Headless.WaitUntilAsync(() => FindDialog() is not null));
        var dialog = FindDialog()!;
        var entries = dialog.FindVisible<Button>().Where(button => button.Classes.Contains("confirmation-item")).ToList();
        dialog.Click(entries[1]);
        var acceptButton = dialog.FindVisible<Button>().Single(button => button.IsDefault);
        Assert.Equal("Open (2 left)", acceptButton.Content);
        dialog.Click(acceptButton);
        await running;

        Assert.Equal(["b", "a,c"], runs);
        Assert.False(dialog.IsVisible);
        presenterOwner.Close();
    });

    [Fact]
    public Task ClosingDialog_Cancels() => Headless.Run(async () =>
    {
        var runs = new List<string>();
        var presenterOwner = Headless.Show(new Panel());
        var runner = new NodeActionRunner(new WindowPresenter(presenterOwner), NullLogger<NodeActionRunner>.Instance);
        var action = await CreateActionAsync(runs, "a", "b");

        var running = runner.RunAsync([action]);
        Assert.True(await Headless.WaitUntilAsync(() => FindDialog() is not null));
        FindDialog()!.Close();
        await running;

        Assert.Empty(runs);
        presenterOwner.Close();
    });

    private static NodeActionConfirmationWindow? FindDialog()
    {
        Headless.Pump();
        return ShownDialogs.LastOrDefault(window => window.IsVisible);
    }

    private static async Task<NodeAction> CreateActionAsync(List<string> runs, params string[] names)
    {
        var store = new NodeStore(new FlatNodeProvider(names), NullLogger<NodeStore>.Instance);
        var nodes = new List<Node>();
        foreach (var name in names)
            nodes.Add((await store.ResolveAsync(NodePath.Parse($"test:///{name}"))).Node!);
        return new NodeAction("test", "Open", nodes, (targets, _) =>
        {
            runs.Add(string.Join(',', targets.Select(target => target.Attributes.DisplayName)));
            return Task.CompletedTask;
        })
        {
            ConfirmationQuestion = "Open them?",
        };
    }

    private sealed class WindowPresenter(Window owner) : INodeActionConfirmationPresenter
    {
        public Task ShowAsync(NodeActionConfirmationViewModel confirmation)
        {
            var dialog = new NodeActionConfirmationWindow(confirmation);
            ShownDialogs.Add(dialog);
            return dialog.ShowDialog(owner);
        }
    }

    private sealed class FlatNodeProvider(string[] names) : INodeRootProvider
    {
        public string Name => "Flat";

        public string Scheme => "test";

        public NodeAttributes DescribeRoot() => new("Root", IsContainer: true);

        public ValueTask<NodeDescriptor?> DiscoverChildAsync(Node parent, string segment, CancellationToken cancellationToken)
            => ValueTask.FromResult(names.Contains(segment) ? new NodeDescriptor(segment, new NodeAttributes(segment, IsContainer: true)) : null);

        public ValueTask<IReadOnlyList<NodeDescriptor>> DiscoverChildrenAsync(Node parent, CancellationToken cancellationToken)
            => ValueTask.FromResult<IReadOnlyList<NodeDescriptor>>([]);

        public void StartObservingNode(Node node, INodeStore store)
        {
        }

        public void StopObservingNode(Node node)
        {
        }
    }

    private static readonly List<NodeActionConfirmationWindow> ShownDialogs = [];
}
