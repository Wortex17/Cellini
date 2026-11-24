namespace Cellini.GUILib.Widgets.NodeActions;

public enum NodeActionConfirmationResult
{
    /// <summary>
    /// Run the action on the nodes not run on one by one yet, and the other actions
    /// </summary>
    Accepted,

    /// <summary>
    /// Leave this action out, but run the other actions
    /// </summary>
    Skipped,

    /// <summary>
    /// Run none of the actions
    /// </summary>
    Cancelled,
}
