using Cellini.Core.Paths;
using Cellini.Testkit.Synthetic;

namespace Cellini.Testkit.Perf;

/// <summary>
/// Synthetic trees shared by the scenarios
/// </summary>
public static class PerfTrees
{
    public const int HugeFileCount = 50_000;
    public const int HugeFolderCount = 50;
    public const int ManyFoldersFolderCount = 5_000;
    public const int ManyFoldersFileCount = 100;
    public const int SmallFileCount = 20;

    public static NodePath HugePath { get; } = SyntheticNodeProvider.GetPath("huge");

    public static NodePath ManyFoldersPath { get; } = SyntheticNodeProvider.GetPath("many-folders");

    public static NodePath SmallPath { get; } = SyntheticNodeProvider.GetPath("small");

    /// <summary>
    /// The root holds <c>huge</c> (50,000 files and 50 folders), <c>many-folders</c> (5,000 folders and 100 files) and <c>small</c> (20 files)
    /// </summary>
    public static SyntheticFolder Standard(PerfScale scale) => new("Synthetic")
    {
        Folders =
        [
            new SyntheticFolder("huge", scale.Count(HugeFileCount)) { GeneratedFolderCount = HugeFolderCount },
            new SyntheticFolder("many-folders", ManyFoldersFileCount) { GeneratedFolderCount = scale.Count(ManyFoldersFolderCount) },
            new SyntheticFolder("small", SmallFileCount),
        ],
    };
}
