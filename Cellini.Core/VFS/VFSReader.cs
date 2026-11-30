namespace Cellini.Core.VFS;

/// <summary>
/// A pure wrapper around a VFS, whose operations carry its <see cref="Reason"/>. Caches nothing.
/// </summary>
/// <remarks>
/// Created by <see cref="IVirtualFileSystem.CreateReader"/>. Disposable like every reader, though disposing it releases nothing.
/// </remarks>
public sealed class VFSReader(IVFSReader source, VFSReason reason) : IVFSReader, IDisposable
{
    /// <returns>The reasoning scope of this reader. Reasons given per call are appended to it.</returns>
    public VFSReason Reason { get; } = reason;

    public Task<IReadOnlyList<VFSEntry>> ListAsync(VFSPath folderPath, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        return source.ListAsync(folderPath, WithReason(options), cancellationToken);
    }

    public Task<VFSEntry?> GetEntryAsync(VFSPath path, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        return source.GetEntryAsync(path, WithReason(options), cancellationToken);
    }

    public Task<ReadOnlyMemory<byte>> ReadHeaderAsync(VFSPath filePath, int size, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        return source.ReadHeaderAsync(filePath, size, WithReason(options), cancellationToken);
    }

    public Task<Stream> OpenReadAsync(VFSPath filePath, VFSReadOptions options = default, CancellationToken cancellationToken = default)
    {
        return source.OpenReadAsync(filePath, WithReason(options), cancellationToken);
    }

    public void Dispose()
    {
    }

    private VFSReadOptions WithReason(VFSReadOptions options) => options with { Reason = Reason.Append(options.Reason) };
}
