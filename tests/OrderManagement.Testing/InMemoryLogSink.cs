using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace OrderManagement.Testing;

/// <summary>Captures everything the application logs, so tests can assert on structured properties.</summary>
public sealed class InMemoryLogSink : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _events = new();

    public IReadOnlyList<LogEvent> Events => [.. _events];

    public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);

    public void Clear() => _events.Clear();
}
