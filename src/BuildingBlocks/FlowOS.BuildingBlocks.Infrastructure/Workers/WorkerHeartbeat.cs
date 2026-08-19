// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// One worker's liveness, as observed by <see cref="IWorkerHeartbeatRegistry"/>.
/// <para>
/// <see cref="StartedAtUtc"/> is the clock a never-yet-run worker is judged against: without it a
/// worker that has never ticked is indistinguishable from one that ticked long ago, and both would
/// read as stale from the first second of process life.
/// </para>
/// </summary>
public sealed record WorkerHeartbeat(
    string Name,
    TimeSpan Interval,
    TimeSpan StalenessThreshold,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? LastRunUtc,
    DateTimeOffset? LastSuccessUtc,
    WorkerTickOutcome? LastOutcome,
    string? LastError,
    long TotalTicks,
    long FailedTicks)
{
    /// <summary>
    /// Time since the worker last reported a tick — or, before its first tick, since the process
    /// started. This is the quantity the health check and the staleness gauge are both computed from.
    /// </summary>
    public TimeSpan SilenceFor(DateTimeOffset nowUtc) => nowUtc - (LastRunUtc ?? StartedAtUtc);

    public bool IsStale(DateTimeOffset nowUtc) => SilenceFor(nowUtc) > StalenessThreshold;
}
