using Cellini.Core.NodeGraphR2;
using Cellini.Core.NodeGraphR2.FileSystem;

namespace Cellini.GUILib.Nodes;

/// <summary>
/// Follows the changes of a cnode and of its <c>fs</c> fnode as one, eg. for a row showing a file.
/// </summary>
/// <remarks>
/// The data of the <c>fs</c> fnode changes on the fnode, not on its cnode, and the fnode may come and go. So it is followed as it comes.
/// The callback runs on the graph's update loop, so marshal it to the UI thread. Dispose to stop.
/// </remarks>
public sealed class FsNodeChangeSubscription : IDisposable
{
    /// <param name="handleChange">Called with the kinds that changed on the cnode, and with <see cref="NodeChangeKinds.Data"/> when the <c>fs</c> data changed</param>
    public FsNodeChangeSubscription(ICNode cnode, Action<NodeChangeKinds> handleChange)
    {
        _cnode = cnode;
        _handleChange = handleChange;
        cnode.Changed += HandleCNodeChanged;
        BindFsNode();
    }

    public void Dispose()
    {
        _cnode.Changed -= HandleCNodeChanged;
        lock (_lock)
        {
            _isDisposed = true;
            if (_fsNode is not null)
                _fsNode.Changed -= HandleFsNodeChanged;
            _fsNode = null;
        }
    }

    private void HandleCNodeChanged(object? sender, NodeChangedEventArgs e)
    {
        if (e.Kinds.HasFlag(NodeChangeKinds.FNodes))
            BindFsNode();
        _handleChange(e.Kinds);
    }

    private void HandleFsNodeChanged(object? sender, NodeChangedEventArgs e)
    {
        if (e.Kinds.HasFlag(NodeChangeKinds.Data))
            _handleChange(NodeChangeKinds.Data);
    }

    private void BindFsNode()
    {
        var fsNode = _cnode.GetFNode(FsFacetData.Facet);
        lock (_lock)
        {
            if (_isDisposed || fsNode == _fsNode)
                return;
            if (_fsNode is not null)
                _fsNode.Changed -= HandleFsNodeChanged;
            _fsNode = fsNode;
            if (_fsNode is not null)
                _fsNode.Changed += HandleFsNodeChanged;
        }
    }

    private readonly ICNode _cnode;
    private readonly Action<NodeChangeKinds> _handleChange;
    private readonly Lock _lock = new();
    private IFNode? _fsNode;
    private bool _isDisposed;
}
