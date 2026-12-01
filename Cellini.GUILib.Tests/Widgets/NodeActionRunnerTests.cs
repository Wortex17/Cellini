using Cellini.Core.Actions;
using Cellini.Core.NodeGraphR2;
using Cellini.GUILib.Widgets.NodeActions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.GUILib.Tests.Widgets;

public class NodeActionRunnerTests
{
    [Fact]
    public async Task Accept_RunsRemainingNodesAndOtherActions()
    {
        var nodes = await CreateNodesAsync("a", "b", "c");
        var log = new List<string>();
        var windows = CreateAction("windows", nodes, log, confirm: true);
        var files = CreateAction("files", nodes, log);
        var presenter = new ScriptedPresenter(confirmation =>
        {
            confirmation.Items[1].RunCommand.Execute(null);
            confirmation.AcceptCommand.Execute(null);
        });

        await new NodeActionRunner(presenter, NullLogger<NodeActionRunner>.Instance).RunAsync([windows, files]);

        Assert.Equal(["windows b", "windows a,c", "files a,b,c"], log);
    }

    [Fact]
    public async Task Skip_RunsOnlyOtherActions()
    {
        var nodes = await CreateNodesAsync("a", "b");
        var log = new List<string>();
        var presenter = new ScriptedPresenter(confirmation => confirmation.SkipCommand.Execute(null));

        await new NodeActionRunner(presenter, NullLogger<NodeActionRunner>.Instance).RunAsync([CreateAction("windows", nodes, log, confirm: true), CreateAction("files", nodes, log)]);

        Assert.Equal(["files a,b"], log);
    }

    [Fact]
    public async Task Cancel_RunsNothingButSingleNodesRunBefore()
    {
        var nodes = await CreateNodesAsync("a", "b");
        var log = new List<string>();
        var presenter = new ScriptedPresenter(confirmation =>
        {
            confirmation.Items[0].RunCommand.Execute(null);
            confirmation.Items[0].RunCommand.Execute(null);
            confirmation.Cancel();
        });

        await new NodeActionRunner(presenter, NullLogger<NodeActionRunner>.Instance).RunAsync([CreateAction("files", nodes, log), CreateAction("windows", nodes, log, confirm: true)]);

        Assert.Equal(["windows a", "windows a"], log);
    }

    [Fact]
    public async Task SingleNode_RunsWithoutAsking()
    {
        var nodes = await CreateNodesAsync("a");
        var log = new List<string>();
        var presenter = new ScriptedPresenter(_ => throw new InvalidOperationException("Should not ask"));

        await new NodeActionRunner(presenter, NullLogger<NodeActionRunner>.Instance).RunAsync([CreateAction("windows", nodes, log, confirm: true)]);

        Assert.Equal(["windows a"], log);
    }

    [Fact]
    public async Task Confirmation_MarksDoneItemsInAcceptLabel()
    {
        var nodes = await CreateNodesAsync("a", "b", "c");
        var confirmation = new NodeActionConfirmationViewModel(CreateAction("windows", nodes, [], confirm: true), (_, _) => Task.CompletedTask);

        confirmation.Items[0].RunCommand.Execute(null);

        Assert.True(confirmation.Items[0].IsDone);
        Assert.Equal("windows (2 left)", confirmation.AcceptLabel);
        Assert.Equal(["b", "c"], confirmation.RemainingNodes.Select(node => node.Name));
    }

    private static NodeAction CreateAction(string id, IReadOnlyList<INode> nodes, List<string> log, bool confirm = false)
        => new(id, id, nodes, (targets, _) =>
        {
            log.Add($"{id} {string.Join(',', targets.Select(target => target.Name))}");
            return Task.CompletedTask;
        })
        {
            ConfirmationQuestion = confirm ? $"{id}?" : null,
        };

    private static Task<IReadOnlyList<INode>> CreateNodesAsync(params string[] names)
    {
        return Task.FromResult<IReadOnlyList<INode>>([.. names.Select(name => new TestNode(NodePath.Root.Append(name)))]);
    }

    private sealed class ScriptedPresenter(Action<NodeActionConfirmationViewModel> answer) : INodeActionConfirmationPresenter
    {
        public Task ShowAsync(NodeActionConfirmationViewModel confirmation)
        {
            answer(confirmation);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// A node that only has an identity and a path, as the runner never looks further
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
}
