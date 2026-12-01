namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Options of a <see cref="NodeGraph"/>. Immutable.
/// </summary>
/// <param name="IsCleanupEnabled">
/// Whether the cleanup discards nodes that are not retained, see design/NodeGraph.md, "Cleanup".
/// May be disabled, eg. for testing. Nodes that would not survive a cleanup are still not created.
/// </param>
/// <param name="MaxConcurrentAttempts">
/// How many materialization attempts may run at once, across all operations, so a listing of a large folder does not start them all at the same time.
/// </param>
public sealed record NodeGraphOptions(bool IsCleanupEnabled = true, int MaxConcurrentAttempts = 32)
{
    public static NodeGraphOptions Default { get; } = new();
}
