// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// Ticks the drain. Deliberately thin: everything worth asserting lives in OutboxDrainer, which a test
// can run once and inspect. A worker whose behaviour can only be observed by waiting for its timer is
// a worker whose behaviour nobody actually checks.
//
// A drain that dies takes the product quiet with it — no notification, no projection — and quiet is the
// one failure mode nobody reports. That is what PeriodicWorker's heartbeat answers: the health check
// (worker:outbox-drain on /health/deep) turns unhealthy once the ticks stop.
public sealed class OutboxDrainWorker : PeriodicWorker
{
    public static readonly TimeSpan DrainInterval = TimeSpan.FromSeconds(5);

    // The shortest time between the START of one drain and the start of the next, whatever woke it. Under a steady stream
    // of inserts every one of them is a NOTIFY, and without a floor the drain would run back to back; the old «a batch that
    // overruns five seconds must not be followed instantly» no longer holds once a wake can end the idle gap.
    public static readonly TimeSpan MinimumGap = TimeSpan.FromMilliseconds(50);

    private const int BatchSize = 100;

    private readonly IServiceScopeFactory _scopes;
    private readonly OutboxWake _wake;
    private readonly Stopwatch _sinceTickStarted = new();
    private volatile bool _retryAtInterval;

    public OutboxDrainWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopes,
        OutboxWake wake,
        ILogger<OutboxDrainWorker> logger)
        : base(heartbeat, logger)
    {
        _scopes = scopes;
        _wake = wake;
    }

    // Idle gap after each drain, as before: a batch of 100 events that overruns five seconds should not
    // be followed instantly by the next one.
    protected override WorkerPacing Pacing => WorkerPacing.AfterTick;

    // #7839 (D24-A0-9): the idle gap ends EARLY when PostgreSQL says a row went into the outbox, so a signal does not wait
    // out the rest of a five-second cycle. The interval is unchanged and is still the fallback — a NOTIFY that is lost, a
    // listener that is down, a restart — and the heartbeat is still measured against it.
    //
    // Two things a wake must NOT do, both about failure:
    //  · After a drain that recorded a failure it is IGNORED and the worker waits the whole interval. The drain has no
    //    backoff of its own: a failed message is retried on every drain and poisoned after MaxAttempts, so five drains
    //    triggered by five inserts a few milliseconds apart would turn a one-second blip (a deadlock, a dropped
    //    connection) into an event that is never delivered, where it used to have about twenty-five seconds to recover.
    //    The healthy path keeps the latency win; a failing one keeps the old cadence.
    //  · It never starts a drain sooner than MinimumGap after the previous one started.
    protected override async Task DelayAsync(TimeSpan interval, CancellationToken cancellationToken)
    {
        if (_retryAtInterval)
        {
            await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            return;
        }

        var floor = MinimumGap - _sinceTickStarted.Elapsed;
        if (floor > TimeSpan.Zero)
            await Task.Delay(floor, cancellationToken).ConfigureAwait(false);

        await _wake.WaitAsync(interval, cancellationToken).ConfigureAwait(false);
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        _sinceTickStarted.Restart();
        _retryAtInterval = true; // until this drain says otherwise: an exception out of it is a failure too

        using var scope = _scopes.CreateScope();
        var drainer = scope.ServiceProvider.GetRequiredService<OutboxDrainer>();
        await drainer.DrainAsync(BatchSize, cancellationToken).ConfigureAwait(false);

        _retryAtInterval = drainer.HadFailures;
    }
}
