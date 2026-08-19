// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Attendance;

// #3142 — the clock. A thin timer around ClassLifecycleSweeper: every PollInterval it opens a fresh child
// scope (never the request/circuit's — this is a hosted service with no circuit) and runs one sweep. The
// decision of WHAT to open lives in the sweeper; this class only decides WHEN. Mirrors
// WaitlistPromotionExpiryWorker (#2602), the precedent for a Web-hosted, multi-module timer.
internal sealed class ClassLifecycleService : PeriodicWorker
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ClassLifecycleService> _logger;

    public ClassLifecycleService(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<ClassLifecycleService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // One bad sweep must not kill the timer — PeriodicWorker logs it, records a failed tick, and the next
    // tick tries again. A slot that failed to open this tick is re-considered next tick (still no occurrence).
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<ClassLifecycleSweeper>();
        var opened = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (opened > 0)
            _logger.LogInformation("ClassLifecycle: auto-opened {Count} occurrence(s) this sweep.", opened);
    }
}
