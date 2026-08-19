// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace FlowOS.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// In-memory liveness state for every periodic worker in the process, and the source of the
/// <c>FlowOS.Workers</c> meter.
/// <para>
/// The meter lives here rather than in a separate metrics type because the two observable gauges must
/// read this registry's own snapshot on each collection: splitting them would need the meter to hold
/// the registry and the registry to hold the meter.
/// </para>
/// </summary>
public sealed class WorkerHeartbeatRegistry : IWorkerHeartbeatRegistry, IDisposable
{
    public const string MeterName = "FlowOS.Workers";

    private readonly ConcurrentDictionary<string, WorkerHeartbeat> _heartbeats = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider;
    private readonly Meter _meter;
    private readonly Counter<long> _ticks;

    public WorkerHeartbeatRegistry(TimeProvider timeProvider, IMeterFactory meterFactory)
    {
        _timeProvider = timeProvider;
        _meter = meterFactory.Create(MeterName);

        _ticks = _meter.CreateCounter<long>(
            "flowos.worker.ticks",
            unit: "{tick}",
            description: "Worker tick completions, tagged by outcome.");

        _meter.CreateObservableGauge(
            "flowos.worker.silence",
            ObserveSilence,
            unit: "s",
            description: "Seconds since a worker last reported a tick (since host start before its first).");

        _meter.CreateObservableGauge(
            "flowos.worker.stale",
            ObserveStale,
            description: "1 when a worker has been silent for longer than its own staleness threshold, else 0.");
    }

    public void Start(WorkerHeartbeatRegistration registration)
        => _heartbeats[registration.Name] = new WorkerHeartbeat(
            registration.Name,
            registration.Interval,
            registration.StalenessThreshold,
            _timeProvider.GetUtcNow(),
            LastRunUtc: null,
            LastSuccessUtc: null,
            LastOutcome: null,
            LastError: null,
            TotalTicks: 0,
            FailedTicks: 0);

    public void RecordSuccess(string name)
    {
        var now = _timeProvider.GetUtcNow();
        Update(name, current => current with
        {
            LastRunUtc = now,
            LastSuccessUtc = now,
            LastOutcome = WorkerTickOutcome.Succeeded,
            LastError = null,
            TotalTicks = current.TotalTicks + 1,
        });

        _ticks.Add(1, new KeyValuePair<string, object?>("worker", name), OutcomeTag(WorkerTickOutcome.Succeeded));
    }

    public void RecordFailure(string name, string error)
    {
        var now = _timeProvider.GetUtcNow();
        Update(name, current => current with
        {
            LastRunUtc = now,
            LastOutcome = WorkerTickOutcome.Failed,
            LastError = error,
            TotalTicks = current.TotalTicks + 1,
            FailedTicks = current.FailedTicks + 1,
        });

        _ticks.Add(1, new KeyValuePair<string, object?>("worker", name), OutcomeTag(WorkerTickOutcome.Failed));
    }

    public WorkerHeartbeat? Get(string name) => _heartbeats.TryGetValue(name, out var heartbeat) ? heartbeat : null;

    public IReadOnlyList<WorkerHeartbeat> Snapshot() => _heartbeats.Values.OrderBy(h => h.Name, StringComparer.Ordinal).ToList();

    public void Dispose() => _meter.Dispose();

    // A tick reported under a name that was never started means the worker's declared name and its
    // reporting name have drifted apart. Left as a silent no-op it produces the exact failure this
    // whole primitive exists to remove: a worker running normally while its health check reports it
    // permanently stale, with nothing to point at. PeriodicWorker calls this OUTSIDE the try/catch
    // that wraps the tick body, so it fails the host loudly instead of being recorded as a tick failure.
    private void Update(string name, Func<WorkerHeartbeat, WorkerHeartbeat> transform)
    {
        if (!_heartbeats.TryGetValue(name, out var current))
            throw new InvalidOperationException($"workers.unregistered_heartbeat:{name}");

        _heartbeats[name] = transform(current);
    }

    private static KeyValuePair<string, object?> OutcomeTag(WorkerTickOutcome outcome)
        => new("outcome", outcome == WorkerTickOutcome.Succeeded ? "succeeded" : "failed");

    private IEnumerable<Measurement<double>> ObserveSilence()
    {
        var now = _timeProvider.GetUtcNow();
        return Snapshot()
            .Select(h => new Measurement<double>(
                h.SilenceFor(now).TotalSeconds,
                new KeyValuePair<string, object?>("worker", h.Name)))
            .ToList();
    }

    private IEnumerable<Measurement<int>> ObserveStale()
    {
        var now = _timeProvider.GetUtcNow();
        return Snapshot()
            .Select(h => new Measurement<int>(
                h.IsStale(now) ? 1 : 0,
                new KeyValuePair<string, object?>("worker", h.Name)))
            .ToList();
    }
}
