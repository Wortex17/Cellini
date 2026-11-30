using Cellini.Core.Assets;

namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Base class for facet data. Disposes once, via <see cref="DoDispose"/>.
/// </summary>
public abstract class FacetNodeData(string displayName, AssetRef? displayIcon = null) : IFacetNodeData
{
    public string DisplayName { get; } = displayName;

    public AssetRef? DisplayIcon { get; } = displayIcon;

    public bool IsDisposed { get; private set; }

    public void Dispose()
    {
        if (IsDisposed)
            return;
        IsDisposed = true;
        DoDispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Called once when the data is disposed, eg. to release asset handles. Does nothing by default.
    /// </summary>
    protected virtual void DoDispose()
    {
    }
}
