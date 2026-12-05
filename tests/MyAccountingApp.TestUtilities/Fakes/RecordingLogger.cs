using Microsoft.Extensions.Logging;

namespace MyAccountingApp.TestUtilities.Fakes;

/// <summary>
/// Logger that keeps what it is told, so that tests can check warnings and errors.
/// </summary>
public class RecordingLogger : ILogger
{
    public List<(LogLevel Level, string Message)> Entries { get; } = new();

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        this.Entries.Add((logLevel, formatter(state, exception)));
}
