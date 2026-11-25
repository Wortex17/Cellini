using Cellini.Core.Store;
using Cellini.GUILib.Threading;
using Cellini.GUILib.Widgets;
using Cellini.RT;

namespace Cellini.Testkit.Perf;

/// <summary>
/// A client (eg. Avalonia, headless or in a real window) as perf scenarios drive it: the browser widget it shows, and what only the view can do.
/// </summary>
/// <remarks>
/// Scenarios change view models directly where they can, eg. to sort or switch the view mode, and ask the client for the rest, eg. scrolling.
/// Called on the client's UI thread only.
/// </remarks>
public interface IPerfClient : IDisposable
{
    /// <summary>
    /// The browser widget the client shows, over the scenario's store
    /// </summary>
    FacetBrowserWidgetViewModel Browser { get; }

    /// <summary>
    /// Lets the client run its pending work, lay out and render once. Completes once the frame is done.
    /// </summary>
    Task RenderAsync();

    /// <summary>
    /// Scrolls the folder content to its last item, like dragging the scroll bar down, and lets the view realize it
    /// </summary>
    Task ScrollFolderContentToEndAsync();

    /// <summary>
    /// Scrolls the folder content back to its first item
    /// </summary>
    Task ScrollFolderContentToStartAsync();

    /// <summary>
    /// Selects every item of the folder content, like Ctrl+A
    /// </summary>
    void SelectAllFolderContent();

    /// <returns>Number of item views the folder content currently holds, eg. data grid rows; stays small when the view virtualizes</returns>
    int CountRealizedFolderContentItems();

    /// <returns>Number of item views the folder tree currently holds</returns>
    int CountRealizedFolderTreeItems();

    /// <summary>
    /// Starts recording rendered frames, eg. to find the longest frame of a step
    /// </summary>
    /// <returns>The recording, <c>null</c> if the client renders no real frames, eg. when headless</returns>
    IPerfFrameRecording? StartFrameRecording();
}

/// <summary>
/// Creates a fresh client for every scenario run, so runs do not share state
/// </summary>
public interface IPerfClientFactory
{
    /// <returns>A name for reports, eg. <c>avalonia-headless</c></returns>
    string ClientName { get; }

    /// <summary>
    /// The UI thread of the clients, used to measure how long it is blocked
    /// </summary>
    IUIDispatcher Dispatcher { get; }

    /// <summary>
    /// Creates and shows a client browsing the store of <paramref name="coreServices"/>, with its actions
    /// </summary>
    /// <remarks>The services are owned by the caller and outlive the client.</remarks>
    Task<IPerfClient> CreateAsync(CoreServices coreServices);
}

/// <summary>
/// A running recording of rendered frames, see <see cref="IPerfClient.StartFrameRecording"/>
/// </summary>
public interface IPerfFrameRecording
{
    /// <returns>The frames rendered since the recording started</returns>
    PerfFrameStats Stop();
}

/// <param name="FrameCount">Number of rendered frames</param>
/// <param name="LongestFrame">The longest time between two frames, ie. the worst hitch a user saw</param>
public sealed record PerfFrameStats(int FrameCount, TimeSpan LongestFrame);
