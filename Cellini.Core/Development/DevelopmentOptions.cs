using Cellini.Core.NodeGraphR2;
using Cellini.Core.Store;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Development;

/// <summary>
/// Command line options that help developing Cellini, eg. by simulating a slow disk. Available in every build, see docs/CommandLine.md.
/// </summary>
/// <param name="MinimumDiscoveryTime"><c>--dev-min-discovery-time</c>: how long every discovery call takes at least; <c>null</c> to not slow down discovery</param>
public sealed record DevelopmentOptions(MinimumDiscoveryTime? MinimumDiscoveryTime)
{
    public const string Usage =
        $"""
        --dev-min-discovery-time {Store.MinimumDiscoveryTime.Syntax}
                                Makes every discovery, eg. listing a folder, take at least this long, to see how Cellini behaves on a busy disk.
        """;

    public const string MinimumDiscoveryTimeOption = "--dev-min-discovery-time";

    /// <returns>Options that change nothing</returns>
    public static DevelopmentOptions None { get; } = new(MinimumDiscoveryTime: null);

    /// <summary>
    /// Reads the options from <paramref name="args"/>. Arguments it does not know are skipped, as they belong to the client.
    /// </summary>
    /// <param name="errors">One message per invalid option; the option is skipped</param>
    public static DevelopmentOptions Parse(IReadOnlyList<string> args, out List<string> errors)
    {
        errors = [];
        MinimumDiscoveryTime? minimumDiscoveryTime = null;
        for (var index = 0; index < args.Count; index++)
        {
            if (args[index] != MinimumDiscoveryTimeOption)
                continue;
            if (index + 1 >= args.Count)
            {
                errors.Add($"{MinimumDiscoveryTimeOption} needs a value: {Store.MinimumDiscoveryTime.Syntax}");
                continue;
            }
            if (Store.MinimumDiscoveryTime.TryParse(args[++index], out var time, out var error))
                minimumDiscoveryTime = time;
            else
                errors.Add(error);
        }
        return new DevelopmentOptions(minimumDiscoveryTime);
    }

    /// <returns><paramref name="rootProvider"/>, wrapped as these options ask, eg. in a <see cref="MinimumDiscoveryTimeProvider"/></returns>
    public INodeRootProvider WrapRootProvider(INodeRootProvider rootProvider, ILoggerFactory loggerFactory)
    {
        return MinimumDiscoveryTime is { } time ? new MinimumDiscoveryTimeProvider(rootProvider, time, loggerFactory.CreateLogger<MinimumDiscoveryTimeProvider>()) : rootProvider;
    }

    /// <returns><paramref name="canonicalProvider"/>, wrapped as these options ask, eg. in a <see cref="MinimumListingTimeCanonicalNodeProvider"/></returns>
    public ICanonicalNodeProvider WrapCanonicalNodeProvider(ICanonicalNodeProvider canonicalProvider, ILoggerFactory loggerFactory)
    {
        return MinimumDiscoveryTime is { } time
            ? new MinimumListingTimeCanonicalNodeProvider(canonicalProvider, time, loggerFactory.CreateLogger<MinimumListingTimeCanonicalNodeProvider>())
            : canonicalProvider;
    }
}
