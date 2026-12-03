using System.IO.Abstractions;
using Cellini.Core.Graph;
using Cellini.Core.Hosting;
using Cellini.Core.Preferences;
using Cellini.Core.Users;
using Cellini.RT;
using Cellini.Testkit.Synthetic;
using Microsoft.Extensions.DependencyInjection;

namespace Cellini.Testkit.Hosting;

/// <summary>
/// Builders of runtimes for tests, perf checks and tools that need a composed runtime, eg. widget tests or the snapshot tool.
/// </summary>
/// <remarks>
/// Start from the common setup of <see cref="CelliniRT"/>, without a desktop shell, so nothing opens files or file manager windows.
/// Log nothing unless <paramref name="args"/> ask for it, eg. with <c>--log-level Debug</c>.
/// Never touch the user's real preferences: the profile is a folder in the temp folder that is never created, the preferences are read-only,
/// and temporary sessions are not cleaned up.
/// Unit tests construct what they test directly instead, see design/Refactoring.md, 6b.
/// </remarks>
public static class TestHosts
{
    /// <summary>
    /// Creates the common setup over <paramref name="fileSystem"/>, eg. a mock file system, or the real one if <c>null</c>.
    /// </summary>
    /// <param name="args">Further command line options, eg. logging or development options.</param>
    public static CelliniHostBuilder CreateBuilder(IFileSystem? fileSystem = null, params string[] args)
    {
        var builder = CelliniRT.CreateCommonBuilder(args, Settings);
        builder.Services.AddSingleton(new CelliniUser(Path.Combine(Path.GetTempPath(), "cellini-test-profile-" + Guid.NewGuid().ToString("N"))));
        builder.Services.AddSingleton(PreferenceLaunchOptions.None with { IsReadOnly = true, CleansUpTemporarySessions = false });
        if (fileSystem is not null)
            builder.Services.AddSingleton(fileSystem);
        return builder;
    }

    /// <summary>
    /// Creates the common setup over the generated tree of <paramref name="provider"/> in place of the file system, with its <c>fs</c> provider.
    /// </summary>
    /// <param name="args">Further command line options, eg. logging or development options.</param>
    public static CelliniHostBuilder CreateSyntheticBuilder(SyntheticCanonicalNodeProvider provider, params string[] args)
    {
        var builder = CreateBuilder(null, args);
        builder.Services.AddSingleton<ICanonicalNodeProvider>(provider);
        builder.Services.AddSingleton(provider.CreateFsProvider());
        return builder;
    }

    private static readonly CelliniHostSettings Settings = new(
        LoggingDefaults: new Dictionary<string, string?> { ["LogLevel:Default"] = "None" },
        IsDesktopShellEnabled: false);
}
