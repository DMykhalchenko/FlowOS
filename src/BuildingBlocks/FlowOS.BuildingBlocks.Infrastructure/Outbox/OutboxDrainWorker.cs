// SPDX-License-Identifier: Apache-2.0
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

    private const int BatchSize = 100;

    private readonly IServiceScopeFactory _scopes;
    private readonly OutboxWake _wake;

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
    protected override async Task DelayAsync(TimeSpan interval, CancellationToken cancellationToken) =>
        await _wake.WaitAsync(interval, cancellationToken).ConfigureAwait(false);

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var drainer = scope.ServiceProvider.GetRequiredService<OutboxDrainer>();
        await drainer.DrainAsync(BatchSize, cancellationToken).ConfigureAwait(false);
    }
}
