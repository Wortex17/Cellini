namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Opens further browsers next to a <see cref="INodeGraphBrowser"/>, eg. new windows of a desktop client or tabs of a web client.
/// Implemented by the client.
/// </summary>
public interface INodeGraphBrowserHost
{
    /// <summary>
    /// Opens a new browser at <paramref name="location"/>
    /// </summary>
    /// <remarks>Call from the thread of the browser, ie. the UI thread.</remarks>
    void OpenBrowser(NodePath location);
}
