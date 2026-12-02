using Avalonia;
using Cellini.Client.AvlGui.Logging;
using Cellini.Core.Hosting;
using Cellini.Core.Logging;
using Cellini.RT;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cellini.Client.AvlGui;

internal static class Program
{
    // Avalonia types must not be touched before AppMain is called, as they are not initialized yet
    [STAThread]
    public static int Main(string[] args)
    {
        // The host owns logging, so it is built first. Option errors before that go to the bootstrap logger of the builder.
        // Disposed last, so the console logger writes out the messages of the shutdown
        using var host = CelliniRT.CreateCommonBuilder(args, new CelliniHostSettings(AvaloniaLogSink.DefaultLevels, LogLevel.Error)).Build();
        var loggerFactory = host.Services.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger(typeof(Program));
        StartupLog.LogProcessStart(logger, typeof(Program).Assembly, args);
        try
        {
            // Avalonia needs the main thread, so the host does not own the GUI's lifetime: it runs around Avalonia
            host.StartAsync().GetAwaiter().GetResult();
            logger.LogDebug("Starting the Avalonia desktop lifetime");
            var exitCode = BuildAvaloniaApp(loggerFactory, host.Services).StartWithClassicDesktopLifetime(args);
            host.StopAsync().GetAwaiter().GetResult();
            logger.LogInformation("Exiting with code {ExitCode}", exitCode);
            return exitCode;
        }
        catch (Exception exception)
        {
            logger.LogCritical(exception, "Cellini crashed");
            throw;
        }
    }

    // Used by the visual designer, which logs nothing and starts no runtime
    public static AppBuilder BuildAvaloniaApp() => BuildAvaloniaApp(NullLoggerFactory.Instance, null);

    private static AppBuilder BuildAvaloniaApp(ILoggerFactory loggerFactory, IServiceProvider? services)
    {
        // Like LogToTrace, before the setup, so its messages are logged as well
        Avalonia.Logging.Logger.Sink = new AvaloniaLogSink(loggerFactory);
        return AppBuilder.Configure(() => new App(loggerFactory, services))
            .UsePlatformDetect();
    }
}
