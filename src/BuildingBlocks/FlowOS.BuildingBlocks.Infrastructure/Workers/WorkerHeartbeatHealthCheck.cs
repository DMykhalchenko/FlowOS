// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FlowOS.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// Reports one worker's liveness on <c>/health/deep</c>.
/// <para>
/// Deep only, deliberately: a stalled sweeper does not stop the app serving requests. Failing
/// <c>ready</c> would pull the instance out of rotation for a problem rotation cannot fix, and failing
/// <c>live</c> would restart the container — the worst available response, because a freshly started
/// worker sweeps immediately and thereby erases the evidence that the long-running one was inert.
/// </para>
/// </summary>
public sealed class WorkerHeartbeatHealthCheck : IHealthCheck
{
    private readonly WorkerHeartbeatRegistration _registration;
    private readonly IWorkerHeartbeatRegistry _registry;
    private readonly TimeProvider _timeProvider;

    public WorkerHeartbeatHealthCheck(
        WorkerHeartbeatRegistration registration,
        IWorkerHeartbeatRegistry registry,
        TimeProvider timeProvider)
    {
        _registration = registration;
        _registry = registry;
        _timeProvider = timeProvider;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
        => Task.FromResult(Evaluate(_timeProvider.GetUtcNow()));

    private HealthCheckResult Evaluate(DateTimeOffset nowUtc)
    {
        var heartbeat = _registry.Get(_registration.Name);

        // The registration is composition-time; the entry appears only when the worker's StartAsync
        // runs. A worker that was never started therefore has no entry at all — which must read as
        // unhealthy, not as silence.
        if (heartbeat is null)
            return HealthCheckResult.Unhealthy(
                $"Worker '{_registration.Name}' never started.",
                data: Data(null));

        var silence = heartbeat.SilenceFor(nowUtc);

        if (heartbeat.IsStale(nowUtc))
        {
            var since = heartbeat.LastRunUtc is null ? "host start" : "its last tick";
            return HealthCheckResult.Unhealthy(
                $"Worker '{heartbeat.Name}' has not ticked since {since} — silent for {silence:g}, "
                + $"threshold {heartbeat.StalenessThreshold:g} (interval {heartbeat.Interval:g}).",
                data: Data(heartbeat));
        }

        if (heartbeat.LastOutcome == WorkerTickOutcome.Failed)
            return HealthCheckResult.Degraded(
                $"Worker '{heartbeat.Name}' is ticking but its last tick failed: {heartbeat.LastError}",
                data: Data(heartbeat));

        return HealthCheckResult.Healthy(
            heartbeat.LastRunUtc is null
                ? $"Worker '{heartbeat.Name}' started, awaiting its first tick."
                : $"Worker '{heartbeat.Name}' last ticked {silence:g} ago.",
            data: Data(heartbeat));
    }

    private IReadOnlyDictionary<string, object> Data(WorkerHeartbeat? heartbeat)
    {
        var data = new Dictionary<string, object>
        {
            ["worker"] = _registration.Name,
            ["interval"] = _registration.Interval.ToString(),
            ["stalenessThreshold"] = _registration.StalenessThreshold.ToString(),
        };

        if (heartbeat is null)
            return data;

        data["startedAtUtc"] = heartbeat.StartedAtUtc;
        data["totalTicks"] = heartbeat.TotalTicks;
        data["failedTicks"] = heartbeat.FailedTicks;

        if (heartbeat.LastRunUtc is { } lastRun)
            data["lastRunUtc"] = lastRun;
        if (heartbeat.LastSuccessUtc is { } lastSuccess)
            data["lastSuccessUtc"] = lastSuccess;
        if (heartbeat.LastError is { } lastError)
            data["lastError"] = lastError;

        return data;
    }
}
