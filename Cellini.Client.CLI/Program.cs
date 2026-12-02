using Cellini.Core.Hosting;
using Cellini.Core.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// The standard output is the command's result, so log to the standard error stream only, and only warnings unless asked for more.
// The host owns logging and is disposed last, so the console logger writes out all messages
var settings = new CelliniHostSettings(new Dictionary<string, string?> { ["LogLevel:Default"] = nameof(LogLevel.Warning) }, LogLevel.Trace, IsDesktopShellEnabled: false);
using var host = CelliniHostBuilder.CreateBarebones(args, settings).Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Cellini.Client.CLI.Program");
StartupLog.LogProcessStart(logger, typeof(Program).Assembly, args);

Console.WriteLine("Cellini.Client.CLI is not implemented yet.");
logger.LogInformation("Exiting with code {ExitCode}", 0);
