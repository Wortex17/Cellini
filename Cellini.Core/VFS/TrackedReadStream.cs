namespace Cellini.Core.VFS;

/// <summary>
/// A read-only stream that keeps its <see cref="VFSOperationKind.OpenRead"/> operation ongoing until it is disposed, and counts the bytes read.
/// </summary>
internal sealed class TrackedReadStream(Stream inner, VFSOperationTracker.TrackedOperation operation) : Stream
{
    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => false;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

    public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        return Count(await inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken));
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        return Count(await inner.ReadAsync(buffer, cancellationToken));
    }

    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException("The stream is read-only.");

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("The stream is read-only.");

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
            operation.End(Interlocked.Read(ref _byteCount));
        }
        base.Dispose(disposing);
    }

    private int Count(int readCount)
    {
        Interlocked.Add(ref _byteCount, readCount);
        return readCount;
    }

    private long _byteCount;
}
