using Cellini.Core.Graph;
using Cellini.Core.Graph.FileSystem;

namespace Cellini.GUILib.Nodes;

/// <summary>
/// Follows the changes of a node shown as an entry, eg. a row showing a file, together with the fnode that describes it, see <see cref="EntryNodes"/>.
/// </summary>
/// <remarks>
/// For a cnode, the data of its entry fnode, eg. <c>fs</c> or <c>archive</c>, changes on that fnode, not on the cnode, and the fnode may come and go.
/// So the fnode is followed as it comes. An fnode is followed directly.
/// The callback runs on the graph's update loop, so marshal it to the UI thread. Dispose to stop.
/// </remarks>
public sealed class EntryNodeChangeSubscription : IDisposable
{
    /// <param name="handleChange">Called with the kinds that changed on the node, and with <see cref="NodeChangeKinds.Data"/> when the entry data changed</param>
    public EntryNodeChangeSubscription(INode node, Action<NodeChangeKinds> handleChange)
    {
        _node = node;
        _handleChange = handleChange;
        node.Changed += HandleNodeChanged;
        BindEntryNode();
    }

    public void Dispose()
    {
        _node.Changed -= HandleNodeChanged;
        lock (_lock)
        {
            _isDisposed = true;
            if (_entryNode is not null)
                _entryNode.Changed -= HandleEntryNodeChanged;
            _entryNode = null;
        }
    }

    private void HandleNodeChanged(object? sender, NodeChangedEventArgs e)
    {
        if (e.Kinds.HasFlag(NodeChangeKinds.FNodes))
            BindEntryNode();
        _handleChange(e.Kinds);
    }

    private void HandleEntryNodeChanged(object? sender, NodeChangedEventArgs e)
    {
        if (e.Kinds.HasFlag(NodeChangeKinds.Data))
            _handleChange(NodeChangeKinds.Data);
    }

    private void BindEntryNode()
    {
        if (_node is not ICNode cnode)
            return; // An fnode reports its data changes itself
        var entryNode = cnode.GetFNode(EntryNodes.GetEntryFacet(cnode));
        lock (_lock)
        {
            if (_isDisposed || entryNode == _entryNode)
                return;
            if (_entryNode is not null)
                _entryNode.Changed -= HandleEntryNodeChanged;
            _entryNode = entryNode;
            if (_entryNode is not null)
                _entryNode.Changed += HandleEntryNodeChanged;
        }
    }

    private readonly INode _node;
    private readonly Action<NodeChangeKinds> _handleChange;
    private readonly Lock _lock = new();
    private IFNode? _entryNode;
    private bool _isDisposed;
}
