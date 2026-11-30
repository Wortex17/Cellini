namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// A pin on a node path, placed with <see cref="INodeGraph.Pin"/>. Disposing it removes the pin.
/// </summary>
/// <remarks>
/// A pin only retains, it never materializes. It holds whatever node exists at its path, also one created after the pin, eg. when the path is discovered again.
/// Pins on the same path are merged, so disposing one keeps the others. See design/NodeGraph.md, "Pins".
/// </remarks>
public sealed class PinHandle : IDisposable
{
    public NodePath Path { get; }

    /// <returns>On a cnode pin, the fnodes of the cnode it retains. Ignored on an fnode pin.</returns>
    public FacetFilter Filter { get; }

    public bool IsDisposed => _isDisposed != 0;

    internal PinHandle(NodePath path, FacetFilter filter, Action<PinHandle> remove)
    {
        Path = path;
        Filter = filter;
        _remove = remove;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
            _remove(this);
    }

    public override string ToString() => $"Pin on {Path} with {Filter}";

    private readonly Action<PinHandle> _remove;
    private int _isDisposed;
}
