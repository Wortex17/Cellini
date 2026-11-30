namespace Cellini.Core.VFS;

/// <summary>
/// Per call options of <see cref="IVFSReader"/>.
/// </summary>
/// <param name="Reason">Why this call reads, appended to the reason of the reader. See <see cref="VFSReason"/>.</param>
/// <param name="SkipCache">Whether to read again and replace a cached result. Readers without a cache ignore it.</param>
public readonly record struct VFSReadOptions(VFSReason? Reason = null, bool SkipCache = false);
