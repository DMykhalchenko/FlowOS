// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Web.Observability;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FlowOS.Tests.Component;

// #5394 — every other periodic log call in FlowOS.Web is conditional on a business event, so a dead
// log pipeline and a quiet day look identical in Loki/podman logs. This worker's whole contract is
// that it does NOT do that: it must log on every tick regardless of state, with nothing to branch on.
public sealed class LoggingHeartbeatWorkerTests
{
    [Fact]
    public void EmitHeartbeat_LogsUnconditionallyAtInformationLevel()
    {
        var heartbeat = new WorkerHeartbeatContext(
            new NoOpHeartbeatRegistry(),
            [new WorkerHeartbeatRegistration(
                typeof(LoggingHeartbeatWorker), "logging-heartbeat", LoggingHeartbeatWorker.HeartbeatInterval, TimeSpan.FromMinutes(20))]);
        var logger = new RecordingLogger<LoggingHeartbeatWorker>();
        var worker = new LoggingHeartbeatWorker(heartbeat, logger);

        worker.EmitHeartbeat();

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("heartbeat", entry.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class NoOpHeartbeatRegistry : IWorkerHeartbeatRegistry
    {
        public void Start(WorkerHeartbeatRegistration registration) { }
        public void RecordSuccess(string name) { }
        public void RecordFailure(string name, string error) { }
        public WorkerHeartbeat? Get(string name) => null;
        public IReadOnlyList<WorkerHeartbeat> Snapshot() => [];
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }
}
