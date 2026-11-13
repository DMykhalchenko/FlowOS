// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;

namespace FlowOS.Web.Scheduling;

// The clock around MinBookingsCancelSweeper (#10300): a thin timer, a fresh child scope per tick (a hosted service has no circuit). Every five minutes is enough — the
// moment is an hour or more before the start, and a class is checked once, so a late tick delays the cancellation by minutes, never skips it. Registered with a
// heartbeat (WorkerHeartbeatCoverageGuardTests).
internal sealed class MinBookingsCancelService : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<MinBookingsCancelService> _logger;

    public MinBookingsCancelService(
        WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<MinBookingsCancelService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<MinBookingsCancelSweeper>();
        var cancelled = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (cancelled > 0)
            _logger.LogInformation("MinBookings: cancelled {Count} class(es) this sweep.", cancelled);
    }
}
