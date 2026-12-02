# Logging

Cellini logs with `Microsoft.Extensions.Logging`, as ASP.NET Core does: classes get an `ILogger<T>`, levels are set in a `Logging` configuration section, and the messages go to the console and, while a debugger is attached, to the debugger.
How to set the levels from the command line is described for users in [CommandLine.md](CommandLine.md#logging).

## Setup

The host of the runtime owns logging, see design/Modules.md in the workspace repository. Every process builds its host at the very start of `Main`, before anything else, and disposes it last:

```csharp
using var host = CelliniRT.CreateCommonBuilder(args, new CelliniHostSettings(defaultValues, LogLevel.Error)).Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(Program));
StartupLog.LogProcessStart(logger, typeof(Program).Assembly, args);
```

- `CelliniHostBuilder` (`Cellini.Core.Hosting`) configures the host's logging from the command line, through `LoggingCommandLine` (`Cellini.Core.Logging`), which reads the logging options into the `Logging` section. Other options are left to the client.
- Until the host is built, the builder logs to a small bootstrap logger on the console: invalid options and modules that fail to configure.
- `StartupLog` logs which client and Core version run on which runtime and OS, and, at `Debug`, the process id, folders and command line.
- Clients pass defaults for the section, eg. the desktop app keeps Avalonia's categories at `Warning`, the CLI logs only warnings by default.
- The CLI logs everything to the standard error stream, as its standard output is its result. The desktop app only sends errors there.
- The desktop app hands Avalonia's own messages to the factory as well, one category per area, eg. `Avalonia.Binding` (`AvaloniaLogSink`).
- Services get their loggers from the container. What the clients create themselves, eg. view models, gets the `ILoggerFactory` of the host passed down by constructors.

## Writing log calls

- Take an `ILogger<T>` of the own class in the constructor, as a required parameter. Classes that create others take an `ILoggerFactory` and create the loggers of what they create.
- Small objects created in many places, eg. `UserPreferences`, may take an optional `ILogger<T>?` that defaults to `NullLogger<T>.Instance`.
- Tests pass `NullLogger<T>.Instance` or `NullLoggerFactory.Instance`.
- Use message templates with named placeholders, never string interpolation: `_logger.LogInformation("Opened window {WindowId} of session {SessionName}", ...)`.
- Name placeholders after what they hold, the same way everywhere: `{SessionName}`, `{WindowId}`, `{NodePath}`, `{FilePath}`, `{ErrorMessage}`.
- Pass the exception as first argument when its stack trace helps, eg. `LogDebug(exception, ...)`. For expected failures, eg. an inaccessible folder, log its message only.

## Levels

| Level | For | Examples |
|---|---|---|
| `Trace` | Very frequent or fine-grained steps | A node resolved, observing a node started, a window activated, preferences saved |
| `Debug` | Steps that help to follow what happened | Navigation, discovering children, preferences loaded, window placement applied and stored, launch options |
| `Information` | Lifecycle events and things a user did | Process start and exit, sessions created, opened, closed and deleted, windows opened and closed, session switches |
| `Warning` | Something failed but Cellini carries on | A navigation that shows an error page, eg. not found or access denied, an invalid typed address, children that could not be discovered, preferences that could not be read or saved, a session open in another process, skipped command line options |
| `Error` | An operation failed for the user | Cellini could not start with the requested session, a navigation that threw unexpectedly |
| `Critical` | The process crashes | An unhandled exception in `Main` |

The default level is `Information`.
