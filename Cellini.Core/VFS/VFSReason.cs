namespace Cellini.Core.VFS;

/// <summary>
/// Why the VFS is asked to read, so it can be analyzed what the app reads and why.
/// </summary>
/// <remarks>
/// A reader is a reasoning scope: the operations through it carry its reason.
/// A reason given per call is appended to that scope, as with logger scopes, eg. <c>discovery: folder/album > discovery: music tags</c>.
/// Operations without any reason are tracked with <see cref="Unknown"/>, so missing reasons can be found.
/// </remarks>
/// <param name="Category">A convention to group operations by, eg. <c>discovery</c> or <c>thumbnail</c>.</param>
/// <param name="Label">Free text, eg. the folder being discovered.</param>
public sealed record VFSReason(string Category, string Label)
{
    public const string UnknownCategory = "unknown";

    /// <returns>The reason of operations nobody gave a reason for.</returns>
    public static VFSReason Unknown { get; } = new(UnknownCategory, "");

    /// <returns>The reason this one was appended to, or <c>null</c> for the outermost scope.</returns>
    public VFSReason? Scope { get; init; }

    /// <returns><paramref name="detail"/> appended to this reason, or this reason if <paramref name="detail"/> is <c>null</c>.</returns>
    public VFSReason Append(VFSReason? detail)
    {
        if (detail is null)
            return this;
        return detail with { Scope = detail.Scope is null ? this : Append(detail.Scope) };
    }

    public override string ToString()
    {
        var own = Label.Length == 0 ? Category : $"{Category}: {Label}";
        return Scope is null ? own : $"{Scope} > {own}";
    }
}
