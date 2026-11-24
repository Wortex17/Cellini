using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using Cellini.Core.Store;

namespace Cellini.Core.Browsing;

/// <summary>
/// A visitor of a <see cref="INodeStore"/> with a location and a history, comparable to a web browser tab.
/// The location is a path; a node only exists for it if the path resolves.
/// </summary>
/// <remarks>
/// UI-independent. Holds no node data itself, it reports its location to the store as <see cref="NodeViewState.Visited"/>.
/// Not thread-safe: call members from one thread (eg. the UI thread). Events are raised on that thread, if it has a <see cref="SynchronizationContext"/>.
/// </remarks>
public interface IFacetBrowser : IDisposable
{
    /// <returns>The current location, <c>null</c> before the first navigation</returns>
    /// <remarks>Follows renames of the location and its ancestors, as do history entries below the renamed node.</remarks>
    NodePath? LocationPath { get; }

    /// <returns>The node at <see cref="LocationPath"/>, <c>null</c> while resolving or if it could not be resolved</returns>
    Node? LocationNode { get; }

    /// <returns>Why <see cref="LocationPath"/> could not be resolved, eg. <see cref="NodeErrorKind.NotFound"/></returns>
    NodeError? LocationError { get; }

    bool IsResolvingLocation { get; }

    bool CanGoBack { get; }

    bool CanGoForward { get; }

    bool CanGoUp { get; }

    /// <summary>
    /// Raised when <see cref="LocationPath"/>, <see cref="LocationNode"/>, <see cref="LocationError"/>, <see cref="IsResolvingLocation"/> or the history changed.
    /// </summary>
    event EventHandler? LocationChanged;

    /// <summary>
    /// Navigates to <paramref name="path"/> and adds the current location to the back history.
    /// Also succeeds if the path cannot be resolved; the location then shows <see cref="LocationError"/>, like a web browser shows a 404 page.
    /// </summary>
    Task NavigateAsync(NodePath path);

    /// <summary>
    /// Goes back <paramref name="steps"/> entries in the history, as far as it goes. The skipped entries become forward entries, like in a web browser.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">When <paramref name="steps"/> is less than 1</exception>
    Task GoBackAsync(int steps = 1);

    /// <summary>
    /// Goes forward <paramref name="steps"/> entries in the history, as far as it goes. The skipped entries become back entries.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">When <paramref name="steps"/> is less than 1</exception>
    Task GoForwardAsync(int steps = 1);

    /// <returns>The location with the back and forward history, <c>null</c> before the first navigation</returns>
    NavigationHistory? CaptureHistory();

    /// <summary>
    /// Replaces the history with <paramref name="history"/> and shows its current location, eg. in a new window copied from another.
    /// </summary>
    Task RestoreHistoryAsync(NavigationHistory history);

    /// <summary>
    /// Navigates to the parent path. Counts as a regular navigation, ie. it adds to the back history.
    /// </summary>
    Task GoUpAsync();

    /// <summary>
    /// Rediscovers the location's children, or resolves the location again if it failed.
    /// </summary>
    Task RefreshAsync();

    /// <summary>
    /// Registers a further view state of this browser, eg. an expanded tree item or a visible list row.
    /// </summary>
    /// <returns>A lease that releases the view state when disposed.</returns>
    IDisposable AcquireViewState(Node node, NodeViewState state);
}
