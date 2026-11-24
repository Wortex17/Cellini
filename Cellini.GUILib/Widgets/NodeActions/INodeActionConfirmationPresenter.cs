namespace Cellini.GUILib.Widgets.NodeActions;

/// <summary>
/// Shows a <see cref="NodeActionConfirmationViewModel"/> to the user, eg. as modal dialog. Implemented by the client.
/// </summary>
public interface INodeActionConfirmationPresenter
{
    /// <summary>
    /// Shows <paramref name="confirmation"/> until it has a <see cref="NodeActionConfirmationViewModel.Result"/>, then closes it.
    /// </summary>
    /// <remarks>
    /// Closing it otherwise, eg. with the window's close button, should <see cref="NodeActionConfirmationViewModel.Cancel"/> it.
    /// A confirmation without result counts as cancelled.
    /// </remarks>
    /// <returns>A task that completes once it is closed</returns>
    Task ShowAsync(NodeActionConfirmationViewModel confirmation);
}
