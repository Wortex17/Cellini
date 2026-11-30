namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Implemented by providers that report changes, eg. the VFS backed cnode provider from its file watchers.
/// </summary>
/// <remarks>
/// The graph subscribes to the cnode provider and to every facet provider that implements it, and applies what they report.
/// The graph never watches anything itself and does not pass changes between providers.
/// </remarks>
public interface INodeChangeReporter
{
    /// <summary>
    /// Raised whenever the provider has changes to report, on any thread, for whatever reason.
    /// </summary>
    event EventHandler<NodeChangeset>? ChangesetReported;
}
