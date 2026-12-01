using Avalonia.Controls;
using Avalonia.Input;
using Cellini.AvaloniaUI.Widgets;
using Cellini.Core.Actions;
using Cellini.Core.NodeGraphR2;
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

    private static Task<NodeAction> CreateActionAsync(List<string> runs, params string[] names)
    {
        IReadOnlyList<INode> nodes = [.. names.Select(name => new TestNode(NodePath.Root.Append(name)))];
        return Task.FromResult(new NodeAction("test", "Open", nodes, (targets, _) =>
        {
            runs.Add(string.Join(',', targets.Select(target => target.Name)));
            return Task.CompletedTask;
        })
        {
            ConfirmationQuestion = "Open them?",
        });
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

    /// <summary>
    /// A node that only has an identity and a path, as the dialog shows only its name
    /// </summary>
    private sealed class TestNode(NodePath path) : INode
    {
        public Guid Id { get; } = Guid.NewGuid();

        public NodePath Path => path;

        public string Name => path.Name;

        public bool IsDetached => false;

        public ChildrenListingState ChildrenState => ChildrenListingState.NotListed;

        public NodeError? ChildrenError => null;

        public event EventHandler<NodeChangedEventArgs>? Changed
        {
            add { }
            remove { }
        }
    }

    private static readonly List<NodeActionConfirmationWindow> ShownDialogs = [];
}
