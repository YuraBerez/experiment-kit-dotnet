using Microsoft.Extensions.Logging;

namespace ExperimentKit.Tests.Fixtures;

/// <summary>A logger provider that keeps the level and the event ID of each entry.</summary>
internal sealed class RecordingLoggerProvider : ILoggerProvider
{
    private readonly List<(LogLevel Level, int EventId)> entries = [];

    public IReadOnlyList<(LogLevel Level, int EventId)> Entries
    {
        get
        {
            lock (entries)
            {
                return [.. entries];
            }
        }
    }

    public bool Has(LogLevel level, int eventId) => Entries.Contains((level, eventId));

    public int Count(int eventId) => Entries.Count(e => e.EventId == eventId);

    public ILogger CreateLogger(string categoryName) => new Logger(this);

    public void Dispose()
    {
    }

    private sealed class Logger(RecordingLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (owner.entries)
            {
                owner.entries.Add((logLevel, eventId.Id));
            }
        }
    }
}
