// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Payments.Application.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Infrastructure;

// #6425 — asks monobank about a Tap-to-Phone REFUND whose callback never came. The charge sweep's sibling
// (TerminalChargeReconciliationWorker); same shape, same windows, a different handler underneath
// (ConfirmMonobankTerminalRefundHandler) because a refund attempt settles independently of the charge it
// reverses. No proactive "never started" expiry here, unlike the charge sweep: a persistent 404 on a
// refund attempt just leaves the original charge RefundOwed for a fresh attempt, and
// PaymentExpiryWorker's 24h reaper is the same backstop every other Pending row already relies on — the
// charge sweep's tighter NotFoundExpiry exists for the desk-urgency case (a client standing at the till),
// which a refund attempt has no symmetric version of.
internal sealed class TerminalRefundReconciliationWorker : PeriodicWorker
{
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan NotFoundExpiry = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan RecentHorizon = TimeSpan.FromHours(1);
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24) + TimeSpan.FromMinutes(30);

    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TerminalRefundReconciliationWorker> _logger;

    public TerminalRefundReconciliationWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<TerminalRefundReconciliationWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ReconcileTerminalRefundsHandler>();

        var result = await handler
            .HandleAsync(new ReconcileTerminalRefundsCommand(DateTimeOffset.UtcNow, Grace, NotFoundExpiry, RecentHorizon, MaxAge), cancellationToken)
            .ConfigureAwait(false);

        if (result.Settled > 0 || result.Failed > 0)
            _logger.LogInformation(
                "T2P refund reconciliation settled {Settled} and failed {Failed} attempt(s) against monobank's status read.",
                result.Settled, result.Failed);
    }
}
