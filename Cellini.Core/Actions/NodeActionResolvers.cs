using Cellini.Core.Desktop;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Actions;

/// <summary>
/// Creates the <see cref="INodeActionResolver"/> with the actions that come with Cellini
/// </summary>
/// <remarks>Providers are registered explicitly for now, as extension discovery is not decided yet.</remarks>
public static class NodeActionResolvers
{
    /// <param name="desktopShell">Opens and reveals files; <c>null</c> to offer browsing actions only, eg. on a platform without a shell or in tests</param>
    public static INodeActionResolver CreateDefault(ILoggerFactory loggerFactory, IDesktopShell? desktopShell)
    {
        var providers = new List<INodeActionProvider> { new BrowsingNodeActionProvider(loggerFactory.CreateLogger<BrowsingNodeActionProvider>()) };
        if (desktopShell is not null)
            providers.Add(new DesktopShellNodeActionProvider(desktopShell));
        return new NodeActionResolver(providers, loggerFactory.CreateLogger<NodeActionResolver>());
    }
}
