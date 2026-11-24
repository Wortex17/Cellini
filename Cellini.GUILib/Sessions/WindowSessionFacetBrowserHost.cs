using Cellini.Core.Browsing;
using Cellini.Core.Paths;

namespace Cellini.GUILib.Sessions;

/// <summary>
/// Opens further browsers of a window as new windows of its session, each with the window's back history plus its location
/// </summary>
public sealed class WindowSessionFacetBrowserHost : IFacetBrowserHost
{
    /// <param name="browser">The window's browser, whose history the new windows start with</param>
    public WindowSessionFacetBrowserHost(IWindowSessionCommands commands, IFacetBrowser browser)
    {
        _commands = commands;
        _browser = browser;
    }

    public void OpenFacetBrowser(NodePath location)
    {
        // Back in the new window returns to where it was opened from, like a navigation
        var history = _browser.CaptureHistory();
        _commands.OpenNewWindow(new NavigationHistory(history is null ? [] : [history.Current, .. history.Back], location, []));
    }

    private readonly IWindowSessionCommands _commands;
    private readonly IFacetBrowser _browser;
}
