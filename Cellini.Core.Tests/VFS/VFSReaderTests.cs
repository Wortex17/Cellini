using System.IO.Abstractions.TestingHelpers;
using System.Text;
using Cellini.Core.VFS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Core.Tests.VFS;

// Samples from design/VFS.md, "Unified file access", "Temporary caching" and "Logging and tracking"
public class VFSReaderTests
{
    [Fact]
    public async Task ListAsync_ListsFolder()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/b.txt", "123");
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a/sub"));
        using var vfs = CreateVirtualFileSystem(fileSystem);

        var entries = await vfs.ListAsync(Path("a"));

        Assert.Equal(["b.txt", "sub"], entries.Select(entry => entry.Name).Order().ToArray());
    }

    [Fact]
    public async Task GetEntryAsync_FindsEntryOrNull()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/b.txt", "123");
        using var vfs = CreateVirtualFileSystem(fileSystem);

        var entry = await vfs.GetEntryAsync(Path("a/b.txt"));

        Assert.Equal(3, entry?.Size);
        Assert.Null(await vfs.GetEntryAsync(Path("a/missing.txt")));
        Assert.Null(await vfs.GetEntryAsync(VFSPath.Root));
    }

    [Fact]
    public async Task ReadHeaderAsync_ReadsFirstBytes()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/b.txt", "0123456789");
        using var vfs = CreateVirtualFileSystem(fileSystem);

        Assert.Equal("0123", Text(await vfs.ReadHeaderAsync(Path("a/b.txt"), 4)));
        Assert.Equal("0123456789", Text(await vfs.ReadHeaderAsync(Path("a/b.txt"), 100)));
        await Assert.ThrowsAnyAsync<IOException>(() => vfs.ReadHeaderAsync(Path("a/missing.txt"), 4));
    }

    [Fact]
    public async Task OpenReadAsync_IsOngoingUntilDisposed()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/clip.mp4", "content");
        using var vfs = CreateVirtualFileSystem(fileSystem);

        var stream = await vfs.OpenReadAsync(Path("a/clip.mp4"), new VFSReadOptions(new VFSReason("playback", "clip")));
        var operation = Assert.Single(vfs.GetOngoingOperations());
        Assert.Equal(VFSOperationKind.OpenRead, operation.Kind);
        Assert.Equal("playback: clip", operation.Reason.ToString());
        Assert.Equal("content", await new StreamReader(stream).ReadToEndAsync());
        await stream.DisposeAsync();

        Assert.Empty(vfs.GetOngoingOperations());
    }

    [Fact]
    public async Task Operations_CarryReasonOfReaderAndCall()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        fileSystem.ListingGate = new ManualResetEventSlim(false);
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateReader(new VFSReason("discovery", "folder/album"));

        var withoutReason = vfs.ListAsync(Path("a"));
        var throughReader = reader.ListAsync(Path("a"), new VFSReadOptions(new VFSReason("discovery", "music tags")));
        var reasons = await WaitForOngoingReasons(vfs, 2);
        fileSystem.ListingGate.Set();
        await Task.WhenAll(withoutReason, throughReader);

        Assert.Equal(["discovery: folder/album > discovery: music tags", "unknown"], reasons.Order().ToArray());
        Assert.Empty(vfs.GetOngoingOperations());
    }

    [Fact]
    public async Task VFSReader_CachesNothing()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateReader(new VFSReason("test", ""));

        await reader.ListAsync(Path("a"));
        await reader.ListAsync(Path("a"));

        Assert.Equal(2, fileSystem.ListingCount);
    }

    [Fact]
    public async Task CachingReader_ListsFolderOnce()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/b.txt", "123");
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateCachingReader(new VFSReason("discovery", "a"));

        await reader.ListAsync(Path("a"));
        AddFile(fileSystem, "a/c.txt", "4");
        var entries = await reader.ListAsync(Path("a"));

        Assert.Equal(1, fileSystem.ListingCount);
        Assert.Equal(["b.txt"], entries.Select(entry => entry.Name).ToArray());
    }

    [Fact]
    public async Task CachingReader_SharesConcurrentReads()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        fileSystem.ListingGate = new ManualResetEventSlim(false);
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateCachingReader(new VFSReason("discovery", "a"));

        var first = reader.ListAsync(Path("a"));
        var second = reader.ListAsync(Path("a"));
        fileSystem.ListingGate.Set();
        await Task.WhenAll(first, second);

        Assert.Equal(1, fileSystem.ListingCount);
    }

    [Fact]
    public async Task CachingReader_SkipCacheReadsAgainAndReplaces()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/b.txt", "123");
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateCachingReader(new VFSReason("discovery", "a"));

        await reader.ListAsync(Path("a"));
        AddFile(fileSystem, "a/c.txt", "4");
        var refreshed = await reader.ListAsync(Path("a"), new VFSReadOptions(SkipCache: true));
        var cached = await reader.ListAsync(Path("a"));

        Assert.Equal(2, fileSystem.ListingCount);
        Assert.Equal(2, refreshed.Count);
        Assert.Same(refreshed, cached);
    }

    [Fact]
    public async Task CachingReader_AnswersEntriesFromCachedListing()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/01.mp3", "123");
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateCachingReader(new VFSReason("discovery", "a"));

        await reader.ListAsync(Path("a"));
        AddFile(fileSystem, "a/02.mp3", "4");

        Assert.Equal(3, (await reader.GetEntryAsync(Path("a/01.mp3")))?.Size);
        // A snapshot of the listing, so the new file is not seen
        Assert.Null(await reader.GetEntryAsync(Path("a/02.mp3")));
    }

    [Fact]
    public async Task CachingReader_CachesEntries()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/b.txt", "123");
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateCachingReader(new VFSReason("discovery", "a"));

        await reader.GetEntryAsync(Path("a/b.txt"));
        AddFile(fileSystem, "a/b.txt", "123456");

        Assert.Equal(3, (await reader.GetEntryAsync(Path("a/b.txt")))?.Size);
        Assert.Equal(6, (await reader.GetEntryAsync(Path("a/b.txt"), new VFSReadOptions(SkipCache: true)))?.Size);
    }

    [Fact]
    public async Task CachingReader_AnswersSmallerHeaderFromCache()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/01.mp3", "0123456789");
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateCachingReader(new VFSReason("discovery", "a"));

        await reader.ReadHeaderAsync(Path("a/01.mp3"), 4);
        AddFile(fileSystem, "a/01.mp3", "abcdefghij");

        Assert.Equal("01", Text(await reader.ReadHeaderAsync(Path("a/01.mp3"), 2)));
        Assert.Equal("0123", Text(await reader.ReadHeaderAsync(Path("a/01.mp3"), 4)));
    }

    [Fact]
    public async Task CachingReader_ReadsAgainForBiggerHeader()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/01.mp3", "0123456789");
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateCachingReader(new VFSReason("discovery", "a"));

        await reader.ReadHeaderAsync(Path("a/01.mp3"), 2);
        AddFile(fileSystem, "a/01.mp3", "abcdefghij");

        Assert.Equal("abcd", Text(await reader.ReadHeaderAsync(Path("a/01.mp3"), 4)));
        Assert.Equal("ab", Text(await reader.ReadHeaderAsync(Path("a/01.mp3"), 2)));
    }

    [Fact]
    public async Task CachingReader_DoesNotReadAgainBeyondEndOfFile()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/b.txt", "abc");
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateCachingReader(new VFSReason("discovery", "a"));

        await reader.ReadHeaderAsync(Path("a/b.txt"), 10);
        AddFile(fileSystem, "a/b.txt", "abcdefghij");

        Assert.Equal("abc", Text(await reader.ReadHeaderAsync(Path("a/b.txt"), 20)));
    }

    [Fact]
    public async Task CachingReader_DoesNotCacheFailures()
    {
        var fileSystem = new TestFileSystem();
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateCachingReader(new VFSReason("discovery", "a"));

        await Assert.ThrowsAnyAsync<IOException>(() => reader.ListAsync(Path("a")));
        AddFile(fileSystem, "a/b.txt", "123");

        Assert.Single(await reader.ListAsync(Path("a")));
    }

    [Fact]
    public async Task CachingReader_PassesStreamsThrough()
    {
        var fileSystem = new TestFileSystem();
        AddFile(fileSystem, "a/clip.mp4", "first");
        using var vfs = CreateVirtualFileSystem(fileSystem);
        using var reader = vfs.CreateCachingReader(new VFSReason("playback", "clip"));

        await using (var stream = await reader.OpenReadAsync(Path("a/clip.mp4")))
            Assert.Equal("first", await new StreamReader(stream).ReadToEndAsync());
        AddFile(fileSystem, "a/clip.mp4", "second");

        await using (var stream = await reader.OpenReadAsync(Path("a/clip.mp4")))
            Assert.Equal("second", await new StreamReader(stream).ReadToEndAsync());
    }

    [Fact]
    public async Task CachingReader_RefusesCallsAfterDispose()
    {
        var fileSystem = new TestFileSystem();
        fileSystem.Mock.AddDirectory(TestFileSystem.NativePath("a"));
        using var vfs = CreateVirtualFileSystem(fileSystem);
        var reader = vfs.CreateCachingReader(new VFSReason("discovery", "a"));

        reader.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.ListAsync(Path("a")));
    }

    [Fact]
    public void Reason_AppendsDetailsToScope()
    {
        var scope = new VFSReason("discovery", "folder/album");

        Assert.Equal("discovery: folder/album > discovery: music tags", scope.Append(new VFSReason("discovery", "music tags")).ToString());
        Assert.Same(scope, scope.Append(null));
        Assert.Equal("a > b > c", new VFSReason("a", "").Append(new VFSReason("c", "") { Scope = new VFSReason("b", "") }).ToString());
    }

    private static async Task<string[]> WaitForOngoingReasons(VirtualFileSystem vfs, int count)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            var operations = vfs.GetOngoingOperations();
            if (operations.Count >= count)
                return [.. operations.Select(operation => operation.Reason.ToString())];
            await Task.Delay(10);
        }
        throw new TimeoutException($"Expected {count} ongoing operations.");
    }

    private static void AddFile(TestFileSystem fileSystem, string relativePath, string content)
    {
        fileSystem.Mock.AddFile(TestFileSystem.NativePath(relativePath), new MockFileData(content));
    }

    private static VFSPath Path(string relativePath)
    {
        Assert.True(VFSPath.TryFromNativePath(TestFileSystem.NativePath(relativePath), out var path));
        return path;
    }

    private static string Text(ReadOnlyMemory<byte> bytes) => Encoding.UTF8.GetString(bytes.Span);

    private static VirtualFileSystem CreateVirtualFileSystem(TestFileSystem fileSystem) => new(fileSystem, NullLogger<VirtualFileSystem>.Instance);
}
