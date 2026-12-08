// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Payments.Application.Commands;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Infrastructure;

// #6425 — asks monobank about a Tap-to-Phone REFUND whose callback never came. The charge sweep's sibling
// (TerminalChargeReconciliationWorker); same shape, same windows, a different handler underneath
// (ConfirmMonobankTerminalRefundHandler) because a refund attempt settles independently of the charge it
// reverses. A persistent 404 on a refund attempt means the operator never opened the link; past NotFoundExpiry
// the attempt is closed as RefundFailed (code ConfirmMonobankTerminalRefundHandler.NeverOpenedCode), the original
// charge stays RefundOwed and a fresh attempt can start (#10905). It is not Expired as a charge is: PaymentExpiryWorker
// no longer touches a refund attempt, whose outcome may be unknown while the money has left (H3), so this sweep is
// what ends an unopened one — the 24h reaper it used to lean on is gone.
internal sealed class TerminalRefundReconciliationWorker : PeriodicWorker
{
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan NotFoundExpiry = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan RecentHorizon = TimeSpan.FromHours(1);
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24) + TimeSpan.FromMinutes(30);

    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TerminalRefundReconciliationWorker> _logger;
    private readonly IConfiguration _configuration;

    public TerminalRefundReconciliationWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<TerminalRefundReconciliationWorker> logger,
        IConfiguration configuration)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _configuration = configuration;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ReconcileTerminalRefundsHandler>();

        // #12401 — the same limit as the online rails' sweep: one setting for «how long a refund may stay unconfirmed».
        var configuredHours = _configuration.GetValue(RefundReconciliationWorker.UnconfirmedAfterHoursKey, RefundReconciliationWorker.DefaultUnconfirmedAfterHours);
        var unconfirmedAfter = TimeSpan.FromHours(configuredHours > 0 ? configuredHours : RefundReconciliationWorker.DefaultUnconfirmedAfterHours);

        var result = await handler
            .HandleAsync(
                new ReconcileTerminalRefundsCommand(DateTimeOffset.UtcNow, Grace, NotFoundExpiry, RecentHorizon, MaxAge, UnconfirmedAfter: unconfirmedAfter),
                cancellationToken)
            .ConfigureAwait(false);

        if (result.Settled > 0 || result.Failed > 0)
            _logger.LogInformation(
                "T2P refund reconciliation settled {Settled} and failed {Failed} attempt(s) against monobank's status read.",
                result.Settled, result.Failed);
    }
}
