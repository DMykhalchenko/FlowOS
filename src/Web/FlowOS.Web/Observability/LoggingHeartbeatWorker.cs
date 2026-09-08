// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;

namespace FlowOS.Web.Observability;

// #5394 — prod's log stream (both the journald copy and the OTLP copy) went silent for two days while
// the process kept serving HTTP normally, and nothing noticed for two days. Every other log call in
// this app is conditional on a business event (an email due, a notification to dispatch), so "nothing
// happened" and "the logging pipeline died" produce the exact same observable output: nothing. This
// worker's only job is to remove that ambiguity — it logs unconditionally, on a fixed cadence, so an
// absence of this line in Loki/podman logs is itself the signal, independent of what else is going on.
//
// This only detects a failure inside a sink's Emit (the case #5394 documents, once SelfLog is enabled
// to surface it) — a fault above that (a faulted enricher, a dead dispatch pipeline) silences this
// worker identically to the rest of the app. The independent side-channel for that case is the
// `flowos.worker.silence` / `flowos.worker.stale` metrics gauges (WorkerHeartbeatRegistry), which run
// on the separate OpenTelemetry Metrics pipeline rather than through Serilog.
internal sealed class LoggingHeartbeatWorker : PeriodicWorker
{
    internal static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(5);

    private readonly ILogger<LoggingHeartbeatWorker> _logger;

    public LoggingHeartbeatWorker(WorkerHeartbeatContext heartbeat, ILogger<LoggingHeartbeatWorker> logger)
        : base(heartbeat, logger)
    {
        _logger = logger;
    }

    protected override Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        EmitHeartbeat();
        return Task.CompletedTask;
    }

    // Separated from ExecuteTickAsync only so a test can call it without going through
    // PeriodicWorker's protected tick plumbing — there is no branch here to cover, on purpose.
    internal void EmitHeartbeat() => _logger.LogInformation("FlowOS.Web logging heartbeat: process alive");
}
