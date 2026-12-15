using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace MagicLink.Host.Tests;

/// <summary>Keeps every exception the host logs, so a test can read why the host stopped.</summary>
internal sealed class ExceptionLog : ILoggerProvider
{
    private readonly ConcurrentQueue<Exception> _exceptions = new();

    /// <summary>Every exception logged so far, in order.</summary>
    public IReadOnlyList<Exception> Exceptions => [.. _exceptions];

    public ILogger CreateLogger(string categoryName) => new Logger(this);

    public void Dispose()
    {
    }

    private sealed class Logger(ExceptionLog log) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (exception is not null)
            {
                log._exceptions.Enqueue(exception);
            }
        }
    }
}
