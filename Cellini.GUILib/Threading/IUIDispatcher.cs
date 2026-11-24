namespace Cellini.GUILib.Threading;

/// <summary>
/// Marshals work to the UI thread of a client, so view models stay independent of a concrete UI framework.
/// </summary>
public interface IUIDispatcher
{
    /// <returns>Whether the calling thread is the UI thread</returns>
    bool CheckAccess();

    /// <summary>
    /// Queues <paramref name="action"/> to run on the UI thread.
    /// </summary>
    void Post(Action action);
}
