// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;

namespace FlowOS.Web.Notifications.ActionItems;

// The clock around PaymentAwaitingPastClassSweeper (#9210): a thin timer, a fresh child scope per tick (a hosted service has no circuit). WHAT is closed lives in the sweeper;
// this class only decides WHEN. Registered with a heartbeat (WorkerHeartbeatCoverageGuardTests).
internal sealed class PaymentAwaitingPastClassService : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PaymentAwaitingPastClassService> _logger;

    public PaymentAwaitingPastClassService(
        WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<PaymentAwaitingPastClassService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<PaymentAwaitingPastClassSweeper>();
        var closed = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (closed > 0)
            _logger.LogInformation("PaymentAwaitingPastClass: closed {Count} item(s) of classes that are over.", closed);
    }
}
