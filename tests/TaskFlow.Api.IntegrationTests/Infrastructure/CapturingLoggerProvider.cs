using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace TaskFlow.Api.IntegrationTests.Infrastructure;

internal sealed record CapturedLog(string Category, string Message, IReadOnlyDictionary<string, object?> Scope);

internal sealed class CapturingLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private readonly ConcurrentQueue<CapturedLog> _entries = new();

    private IExternalScopeProvider _scopeProvider = new LoggerExternalScopeProvider();

    public IReadOnlyList<CapturedLog> Entries => _entries.ToArray();

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(this, categoryName);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopeProvider = scopeProvider;

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(CapturingLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => provider._scopeProvider.Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var scopeValues = new Dictionary<string, object?>();

            provider._scopeProvider.ForEachScope(
                static (scope, values) =>
                {
                    if (scope is not IEnumerable<KeyValuePair<string, object?>> pairs)
                    {
                        return;
                    }

                    foreach (var (key, value) in pairs)
                    {
                        values[key] = value;
                    }
                },
                scopeValues);

            provider._entries.Enqueue(new CapturedLog(category, formatter(state, exception), scopeValues));
        }
    }
}
