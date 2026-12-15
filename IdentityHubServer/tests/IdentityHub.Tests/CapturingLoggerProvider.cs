using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Tests;

public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<CapturedLog> logs = new();

    public IReadOnlyList<CapturedLog> Logs => logs.ToList();

    public ILogger CreateLogger(string categoryName) => new Logger(logs);

    public void Dispose()
    {
    }

    private sealed class Logger(ConcurrentQueue<CapturedLog> logs) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            logs.Enqueue(new CapturedLog(logLevel, formatter(state, exception), exception));
        }
    }
}

public sealed record CapturedLog(LogLevel Level, string Message, Exception? Exception);
