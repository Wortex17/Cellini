using Cellini.Core.Hosting;
using Cellini.Lapidary.Archive;

namespace Cellini.RT;

/// <summary>
/// The common setup of a Cellini runtime: the barebones setup of Core with all modules written for Cellini. See design/Modules.md.
/// </summary>
public static class CelliniRT
{
    /// <summary>
    /// Creates the common setup: <see cref="CelliniHostBuilder.CreateBarebones"/> with the Cellini modules added, eg. <see cref="ArchiveLapidary"/>.
    /// </summary>
    /// <param name="args">The command line, read for logging and development options. Other arguments are left to the client.</param>
    public static CelliniHostBuilder CreateCommonBuilder(string[] args, CelliniHostSettings? settings = null)
    {
        return CelliniHostBuilder.CreateBarebones(args, settings)
            .AddRuntimeModule<ArchiveLapidary>();
    }
}
