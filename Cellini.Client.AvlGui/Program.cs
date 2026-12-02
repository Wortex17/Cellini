using Avalonia;
using Cellini.Client.AvlGui.Logging;
using Cellini.Core.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Client.AvlGui;

internal static class Program
{
    // Avalonia types must not be touched before AppMain is called, as they are not initialized yet
    [STAThread]
    public static int Main(string[] args)
    {
        // Disposed last, so the console logger writes out the messages of the shutdown
        using var loggerFactory = LoggingCommandLine.CreateLoggerFactory(args, AvaloniaLogSink.DefaultLevels, LogLevel.Error, out var optionErrors);
        var logger = loggerFactory.CreateLogger(typeof(Program));
        StartupLog.LogProcessStart(logger, typeof(Program).Assembly, args);
        StartupLog.LogOptionErrors(logger, optionErrors);
        try
        {
            logger.LogDebug("Starting the Avalonia desktop lifetime");
            var exitCode = BuildAvaloniaApp(loggerFactory).StartWithClassicDesktopLifetime(args);
            logger.LogInformation("Exiting with code {ExitCode}", exitCode);
            return exitCode;
        }
        catch (Exception exception)
        {
            logger.LogCritical(exception, "Cellini crashed");
            throw;
        }
    }

    // Used by the visual designer, which logs nothing
    public static AppBuilder BuildAvaloniaApp() => BuildAvaloniaApp(NullLoggerFactory.Instance);

    private static AppBuilder BuildAvaloniaApp(ILoggerFactory loggerFactory)
    {
        // Like LogToTrace, before the setup, so its messages are logged as well
        Avalonia.Logging.Logger.Sink = new AvaloniaLogSink(loggerFactory);
        return AppBuilder.Configure(() => new App(loggerFactory))
            .UsePlatformDetect();
    }
}
