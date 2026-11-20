// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Payments.Application.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Infrastructure;

// #6409 — asks monobank about a Tap-to-Phone payment whose callback never came. The monobank-invoice sweep's sibling
// (MonobankInvoiceReconciliationWorker), on a far shorter clock: an invoice lives an hour at monobank and the
// client pays on their own time, while a desk tap is over in seconds and the client is standing at the desk.
internal sealed class TerminalChargeReconciliationWorker : PeriodicWorker
{
    // Left alone while the operator may still be tapping — the same two minutes as #6408's retry window, which is
    // also the ceiling monobank suggests for polling one payment.
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(2);

    // A 404 this long after the link was opened means the operator never started it in the terminal app. Long
    // enough to cover a phone that finished the charge offline and syncs late; short enough that a studio is not
    // refused a credential rotation (INV-PAY-012) for a charge that never began.
    private static readonly TimeSpan NotFoundExpiry = TimeSpan.FromMinutes(30);

    // Where the recent batch ends and the older one begins (see ReconcileTerminalChargesCommand). A tap is over in
    // seconds, so an hour-old row monobank still calls `pending` is already unusual; past this it no longer competes
    // with the charges a client may still be waiting at the desk for.
    private static readonly TimeSpan RecentHorizon = TimeSpan.FromHours(1);

    // The other edge of the window (#5073): past PaymentExpiryWorker's 24h Ttl by two of its sweep intervals, the
    // same margin and reasoning as MonobankInvoiceReconciliationWorker.MaxAge — the reaper, not this bound, is what
    // removes a row a read never resolves.
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24) + TimeSpan.FromMinutes(30);

    // One tick a minute: a lost callback is noticed while the client is still at the desk. At two batches of 15 (the
    // handler's default) and the status client's 10-second deadline, a monobank refusing every connection costs
    // five minutes a tick — inside the heartbeat's staleness threshold (3 intervals + 5 min grace).
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TerminalChargeReconciliationWorker> _logger;

    public TerminalChargeReconciliationWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<TerminalChargeReconciliationWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ReconcileTerminalChargesHandler>();

        var result = await handler
            .HandleAsync(new ReconcileTerminalChargesCommand(DateTimeOffset.UtcNow, Grace, NotFoundExpiry, RecentHorizon, MaxAge), cancellationToken)
            .ConfigureAwait(false);

        if (result.Settled > 0 || result.Expired > 0 || result.Failed > 0)
            _logger.LogInformation(
                "T2P reconciliation settled {Settled}, failed {Failed} and expired {Expired} payment(s) against monobank's status read.",
                result.Settled, result.Failed, result.Expired);
    }
}
