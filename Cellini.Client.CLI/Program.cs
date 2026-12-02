using Cellini.Core.Logging;
using Microsoft.Extensions.Logging;

// The standard output is the command's result, so log to the standard error stream only, and only warnings unless asked for more.
// Disposed last, so the console logger writes out all messages
using var loggerFactory = LoggingCommandLine.CreateLoggerFactory(args, new Dictionary<string, string?> { ["LogLevel:Default"] = nameof(LogLevel.Warning) },
    LogLevel.Trace, out var optionErrors);
var logger = loggerFactory.CreateLogger("Cellini.Client.CLI.Program");
StartupLog.LogProcessStart(logger, typeof(Program).Assembly, args);
StartupLog.LogOptionErrors(logger, optionErrors);

Console.WriteLine("Cellini.Client.CLI is not implemented yet.");
logger.LogInformation("Exiting with code {ExitCode}", 0);
