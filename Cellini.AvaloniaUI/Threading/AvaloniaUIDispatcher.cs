using Avalonia.Threading;
using Cellini.GUILib.Threading;

namespace Cellini.AvaloniaUI.Threading;

public sealed class AvaloniaUIDispatcher : IUIDispatcher
{
    public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();

    public void Post(Action action) => Dispatcher.UIThread.Post(action);
}
