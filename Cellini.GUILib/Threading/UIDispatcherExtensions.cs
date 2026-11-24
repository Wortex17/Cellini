namespace Cellini.GUILib.Threading;

public static class UIDispatcherExtensions
{
    /// <summary>
    /// Runs <paramref name="action"/> right away when called on the UI thread, otherwise queues it.
    /// Useful for handlers of store events, which may be raised on any thread.
    /// </summary>
    public static void RunOrPost(this IUIDispatcher dispatcher, Action action)
    {
        if (dispatcher.CheckAccess())
            action();
        else
            dispatcher.Post(action);
    }
}
