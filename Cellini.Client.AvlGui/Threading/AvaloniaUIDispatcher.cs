using Avalonia.Threading;
using Cellini.UI.Threading;

namespace Cellini.Client.AvlGui.Threading;

public sealed class AvaloniaUIDispatcher : IUIDispatcher
{
    public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();

    public void Post(Action action) => Dispatcher.UIThread.Post(action);
}
