namespace Cellini.GUILib.Sessions;

/// <summary>
/// The kinds of clients a session holds. Each kind keeps its client files in its own folder of the session, so clients of one kind never touch the others.
/// </summary>
public enum SessionClientKind
{
    /// <summary>
    /// A GUI window, kept in <c>windows/</c>
    /// </summary>
    Window,

    /// <summary>
    /// A CLI terminal, kept in <c>terminals/</c>
    /// </summary>
    Terminal,
}
