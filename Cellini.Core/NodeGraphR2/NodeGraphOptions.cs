namespace Cellini.Core.NodeGraphR2;

/// <summary>
/// Options of a <see cref="NodeGraph"/>. Immutable.
/// </summary>
/// <param name="IsCleanupEnabled">
/// Whether the cleanup discards nodes that are not retained, see design/NodeGraph.md, "Cleanup".
/// May be disabled, eg. for testing. Nodes that would not survive a cleanup are still not created.
/// </param>
public sealed record NodeGraphOptions(bool IsCleanupEnabled = true)
{
    public static NodeGraphOptions Default { get; } = new();
}
