using Cellini.Core.NodeGraphR2;

namespace Cellini.Core.Actions;

/// <summary>
/// Where actions are resolved and run, eg. the browser of a window. Providers offer actions that need a part only if it is there.
/// </summary>
/// <remarks>Compared by reference by <see cref="NodeActionResolver"/>, so create one per browser and keep it.</remarks>
public sealed class NodeActionContext
{
    /// <returns>The browser showing the nodes, eg. for entering a folder; <c>null</c> if there is none</returns>
    public INodeGraphBrowser? Browser { get; }

    /// <returns>Opens further browsers, eg. new windows; <c>null</c> if the client cannot</returns>
    public INodeGraphBrowserHost? BrowserHost { get; }

    public NodeActionContext(INodeGraphBrowser? browser, INodeGraphBrowserHost? browserHost)
    {
        Browser = browser;
        BrowserHost = browserHost;
    }

    /// <summary>
    /// No browser and no host, eg. for a client that only runs actions on given nodes
    /// </summary>
    public static NodeActionContext Empty { get; } = new(null, null);
}
