using System.Collections.Concurrent;
using Avalonia.Logging;
using Microsoft.Extensions.Logging;

namespace Cellini.Client.AvlGui.Logging;

/// <summary>
/// Hands Avalonia's own log messages to an <see cref="ILoggerFactory"/>, one category per area, eg. <c>Avalonia.Binding</c>
/// </summary>
/// <remarks>
/// Install it as <see cref="Logger.Sink"/>. Avalonia logs a lot at <see cref="LogEventLevel.Debug"/> and below,
/// so its categories default to <see cref="LogLevel.Warning"/>, see <see cref="DefaultLevels"/>.
/// </remarks>
internal sealed class AvaloniaLogSink : ILogSink
{
    /// <summary>
    /// Keys of the <c>Logging</c> configuration section that keep Avalonia's categories at warnings, unless the command line says otherwise
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string?> DefaultLevels = new Dictionary<string, string?>
    {
        [$"LogLevel:{CategoryPrefix}"] = nameof(LogLevel.Warning),
    };

    public AvaloniaLogSink(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
    }

    public bool IsEnabled(LogEventLevel level, string area) => GetLogger(area).IsEnabled(ToLogLevel(level));

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate)
    {
        GetLogger(area).Log(ToLogLevel(level), messageTemplate);
    }

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
    {
        GetLogger(area).Log(ToLogLevel(level), messageTemplate, propertyValues);
    }

    private const string CategoryPrefix = "Avalonia";

    private static LogLevel ToLogLevel(LogEventLevel level) => level switch
    {
        LogEventLevel.Verbose => LogLevel.Trace,
        LogEventLevel.Debug => LogLevel.Debug,
        LogEventLevel.Information => LogLevel.Information,
        LogEventLevel.Warning => LogLevel.Warning,
        LogEventLevel.Error => LogLevel.Error,
        _ => LogLevel.Critical,
    };

    // Avalonia logs from several threads
    private ILogger GetLogger(string area) => _loggersByArea.GetOrAdd(area, name => _loggerFactory.CreateLogger($"{CategoryPrefix}.{name}"));

    private readonly ILoggerFactory _loggerFactory;
    private readonly ConcurrentDictionary<string, ILogger> _loggersByArea = new();
}
