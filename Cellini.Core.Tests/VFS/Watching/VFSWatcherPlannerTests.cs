using Cellini.Core.VFS;
using Cellini.Core.VFS.Watching;

namespace Cellini.Core.Tests.VFS.Watching;

public sealed class VFSWatcherPlannerTests
{
    [Fact]
    public void BelowCapacity_EveryFolderIsAwake()
    {
        var awake = VFSWatcherPlanner.SelectAwake([Folder("a", VFSWatchPriority.Low, 1), Folder("b", VFSWatchPriority.High, 2)], maxWatcherCount: 5);

        Assert.Equal([Path("a"), Path("b")], awake.Order(Comparer<VFSPath>.Create((x, y) => string.CompareOrdinal(x.ToString(), y.ToString()))));
    }

    [Fact]
    public void AtCapacity_HighestPriorityStaysAwake_ThenTheOldest()
    {
        VFSWatcherPlanner.Folder[] folders =
        [
            Folder("low-old", VFSWatchPriority.Low, 1),
            Folder("normal-young", VFSWatchPriority.Normal, 5),
            Folder("normal-old", VFSWatchPriority.Normal, 2),
            Folder("high", VFSWatchPriority.High, 9),
        ];

        var awake = VFSWatcherPlanner.SelectAwake(folders, maxWatcherCount: 2);

        Assert.Equal(2, awake.Count);
        Assert.Contains(Path("high"), awake);
        Assert.Contains(Path("normal-old"), awake);
    }

    [Fact]
    public void UnavailableFolders_NeverRun_AndTakeNoCapacity()
    {
        var awake = VFSWatcherPlanner.SelectAwake([Folder("share", VFSWatchPriority.High, 1, isUnavailable: true), Folder("local", VFSWatchPriority.Low, 2)], maxWatcherCount: 1);

        Assert.Equal([Path("local")], awake);
    }

    [Fact]
    public void ZeroCapacity_LetsNothingRun()
    {
        Assert.Empty(VFSWatcherPlanner.SelectAwake([Folder("a", VFSWatchPriority.High, 1)], maxWatcherCount: 0));
    }

    private static VFSWatcherPlanner.Folder Folder(string name, VFSWatchPriority priority, long age, bool isUnavailable = false)
    {
        return new VFSWatcherPlanner.Folder(Path(name), priority, age, isUnavailable);
    }

    private static VFSPath Path(string name) => new("", [name]);
}
