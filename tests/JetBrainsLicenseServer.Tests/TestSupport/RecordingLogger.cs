using Microsoft.Extensions.Logging;

namespace JetBrainsLicenseServer.Tests.TestSupport;

public sealed class RecordingLogger<T> : ILogger<T>
{
    private readonly Lock _lock = new();

    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        lock (_lock)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }
}
