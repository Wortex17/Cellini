namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// A visitor of a <see cref="INodeGraph"/> with a location and a history, comparable to a web browser tab.
/// </summary>
/// <remarks>
/// UI-independent. Pins and materializes its location and holds the pin while it stays there.
/// The widgets showing the location place their own pins, eg. with an expansion to list its children, see design/Refactoring.md, step 5.
/// Not thread-safe: call members from one thread, eg. the UI thread. Events are raised on that thread, if it has a <see cref="SynchronizationContext"/>.
/// </remarks>
public interface INodeGraphBrowser : IDisposable
{
    /// <returns>The graph the browser visits</returns>
    INodeGraph Graph { get; }

    /// <returns>The current location, <c>null</c> before the first navigation</returns>
    /// <remarks>Follows renames of the location and its ancestors, as do the history entries below the renamed node.</remarks>
    NodePath? LocationPath { get; }

    /// <returns>The node at <see cref="LocationPath"/>, <c>null</c> while materializing or if it could not be materialized</returns>
    INode? LocationNode { get; }

    /// <returns>Why <see cref="LocationPath"/> could not be materialized, eg. <see cref="NodeErrorKind.NotFound"/></returns>
    NodeError? LocationError { get; }

    bool IsMaterializingLocation { get; }

    bool CanGoBack { get; }

    bool CanGoForward { get; }

    bool CanGoUp { get; }

    /// <summary>
    /// Raised when <see cref="LocationPath"/>, <see cref="LocationNode"/>, <see cref="LocationError"/>, <see cref="IsMaterializingLocation"/> or the history changed.
    /// </summary>
    event EventHandler? LocationChanged;

    /// <summary>
    /// Navigates to <paramref name="path"/> and adds the current location to the back history.
    /// Also succeeds if the path cannot be materialized; the location then shows <see cref="LocationError"/>, like a web browser shows a 404 page.
    /// </summary>
    /// <remarks>The graph is strict about casing. Pass paths users typed through a <see cref="INodePathCasingResolver"/> first.</remarks>
    /// <exception cref="ArgumentException">When <paramref name="path"/> is no <c>node://</c> path.</exception>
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
    /// <exception cref="ArgumentException">When a path of <paramref name="history"/> is no <c>node://</c> path.</exception>
    Task RestoreHistoryAsync(NavigationHistory history);

    /// <summary>
    /// Navigates to the parent path, ie. <c>..</c>, eg. from an fnode location <c>a.zip:archive:/sub</c> to <c>a.zip:archive:</c>.
    /// Counts as a regular navigation, ie. it adds to the back history.
    /// </summary>
    Task GoUpAsync();

    /// <summary>
    /// Refreshes the location node and lists its children again if a widget expands it, see <see cref="INodeGraph.RefreshAsync"/>.
    /// Materializes the location again if it failed.
    /// </summary>
    Task RefreshAsync();
}
