using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Tests;

public sealed class CapturingLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private readonly ConcurrentQueue<CapturedLog> logs = new();
    private IExternalScopeProvider scopes = new LoggerExternalScopeProvider();

    public IReadOnlyList<CapturedLog> Logs => logs.ToList();

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => scopes = scopeProvider;

    public void Dispose()
    {
    }

    private Dictionary<string, object?> ReadScopes()
    {
        var values = new Dictionary<string, object?>();

        scopes.ForEachScope(
            (scope, state) =>
            {
                foreach (var (name, value) in scope as IEnumerable<KeyValuePair<string, object?>> ?? [])
                {
                    state[name] = value;
                }
            },
            values);

        return values;
    }

    private sealed class Logger(CapturingLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => provider.scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            provider.logs.Enqueue(
                new CapturedLog(logLevel, formatter(state, exception), exception, category, provider.ReadScopes()));
        }
    }
}

public sealed record CapturedLog(
    LogLevel Level, string Message, Exception? Exception, string Category, IReadOnlyDictionary<string, object?> Scopes);
