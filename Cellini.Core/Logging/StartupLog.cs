using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Cellini.Core.Logging;

/// <summary>
/// Startup messages every Cellini process logs first, so a log tells which build ran where
/// </summary>
public static class StartupLog
{
    /// <summary>
    /// Logs the client, the versions of it and of <c>Cellini.Core</c>, the runtime and the operating system at <see cref="LogLevel.Information"/>,
    /// and process details like the command line at <see cref="LogLevel.Debug"/>
    /// </summary>
    /// <param name="clientAssembly">The client's entry assembly, eg. <c>Cellini.Client.AvlGui</c></param>
    public static void LogProcessStart(ILogger logger, Assembly clientAssembly, IReadOnlyList<string> args)
    {
        logger.LogInformation("Starting {ClientName} {ClientVersion} with Cellini.Core {CoreVersion}",
            clientAssembly.GetName().Name, GetVersion(clientAssembly), GetVersion(typeof(StartupLog).Assembly));
        logger.LogInformation("Running on {FrameworkDescription} ({RuntimeIdentifier}), {OSDescription}",
            RuntimeInformation.FrameworkDescription, RuntimeInformation.RuntimeIdentifier, RuntimeInformation.OSDescription);
        logger.LogDebug("Process {ProcessId} in {WorkingDirectory}, started from {BaseDirectory}",
            Environment.ProcessId, Environment.CurrentDirectory, AppContext.BaseDirectory);
        logger.LogDebug("Command line arguments: {Arguments}", args);
    }

    /// <summary>
    /// Logs the messages of options that could not be read, eg. from <see cref="LoggingCommandLine.CreateLoggerFactory"/>, as warnings
    /// </summary>
    public static void LogOptionErrors(ILogger logger, IEnumerable<string> errors)
    {
        foreach (var error in errors)
            logger.LogWarning("Skipped a command line option: {OptionError}", error);
    }

    /// <returns>The informational version, eg. <c>1.0.0+abc123</c>, or the assembly version if there is none</returns>
    private static string GetVersion(Assembly assembly)
    {
        return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "unknown";
    }
}
