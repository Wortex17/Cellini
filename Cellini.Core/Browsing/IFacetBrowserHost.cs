using Cellini.Core.Paths;

namespace Cellini.Core.Browsing;

/// <summary>
/// Opens further browsers next to a <see cref="IFacetBrowser"/>, eg. new windows of a desktop client or tabs of a web client.
/// Implemented by the client.
/// </summary>
public interface IFacetBrowserHost
{
    /// <summary>
    /// Opens a new browser at <paramref name="location"/>
    /// </summary>
    /// <remarks>Call from the thread of the browser, ie. the UI thread.</remarks>
    void OpenFacetBrowser(NodePath location);
}
