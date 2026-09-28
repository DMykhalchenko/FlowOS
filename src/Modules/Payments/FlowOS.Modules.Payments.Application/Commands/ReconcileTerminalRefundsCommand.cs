// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #6425 — the Refund-kind sibling of ReconcileTerminalChargesCommand (#6409): a lost callback on a monobank
// Tap-to-Phone REFUND is asked about the same way, through ConfirmMonobankTerminalRefundHandler, the one
// path a refund attempt settles on (INV-PAY-023/024). Kept as its own command rather than a Kind parameter
// widening the charge sweep because the two ask through different handlers (ConfirmTerminalChargeHandler
// vs ConfirmMonobankTerminalRefundHandler) and there is no shared caller to widen for.
public sealed record ReconcileTerminalRefundsCommand(
    DateTimeOffset Now, TimeSpan Grace, TimeSpan NotFoundExpiry, TimeSpan RecentHorizon, TimeSpan MaxAge, int BatchSize = 15)
{
    public TimeSpan NotFoundExpiry { get; } = NotFoundExpiry > Grace
        ? NotFoundExpiry
        : throw new ArgumentOutOfRangeException(nameof(NotFoundExpiry), NotFoundExpiry, $"NotFoundExpiry must be greater than Grace ({Grace}).");

    public TimeSpan RecentHorizon { get; } = RecentHorizon > NotFoundExpiry
        ? RecentHorizon
        : throw new ArgumentOutOfRangeException(nameof(RecentHorizon), RecentHorizon, $"RecentHorizon must be greater than NotFoundExpiry ({NotFoundExpiry}).");

    public TimeSpan MaxAge { get; } = MaxAge > RecentHorizon
        ? MaxAge
        : throw new ArgumentOutOfRangeException(nameof(MaxAge), MaxAge, $"MaxAge must be greater than RecentHorizon ({RecentHorizon}).");
}

public sealed record TerminalRefundsReconciled(int Settled, int Failed);

public sealed class ReconcileTerminalRefundsHandler
{
    private readonly IPaymentRepository _payments;
    private readonly ConfirmMonobankTerminalRefundHandler _confirm;
    private readonly ILogger<ReconcileTerminalRefundsHandler> _logger;

    public ReconcileTerminalRefundsHandler(
        IPaymentRepository payments, ConfirmMonobankTerminalRefundHandler confirm, ILogger<ReconcileTerminalRefundsHandler> logger)
    {
        _payments = payments;
        _confirm = confirm;
        _logger = logger;
    }

    public async Task<TerminalRefundsReconciled> HandleAsync(ReconcileTerminalRefundsCommand command, CancellationToken cancellationToken)
    {
        var recent = await _payments
            .GetStuckTerminalRefundsAsync(command.Now - command.Grace, command.Now - command.RecentHorizon, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);
        var older = await _payments
            .GetStuckTerminalRefundsAsync(command.Now - command.RecentHorizon, command.Now - command.MaxAge, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        var settled = 0;
        var failed = 0;

        foreach (var attempt in recent.Concat(older))
        {
            // Every row isolated, same as ReconcileTerminalChargesHandler: a row that throws on every tick
            // must not starve every younger row behind it in an oldest-first batch.
            try
            {
                var outcome = await _confirm
                    .HandleAsync(new ConfirmMonobankTerminalRefundCommand(attempt.TenantId, attempt.Id), cancellationToken)
                    .ConfigureAwait(false);

                switch (outcome)
                {
                    case TerminalRefundOutcome.Completed:
                        settled++;
                        break;
                    case TerminalRefundOutcome.Failed:
                        failed++;
                        break;
                        // No expiry here, unlike the charge sweep: a refund attempt monobank has never seen
                        // means the operator never opened the link, and the original charge simply stays
                        // RefundOwed for a fresh attempt to be started — there is no separate "never started"
                        // presumption to record on a Refund-kind row the way Expire() records one for a charge.
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "T2P refund reconciliation failed for attempt {PaymentId}; left for the next sweep.", attempt.Id);
            }
        }

        return new TerminalRefundsReconciled(settled, failed);
    }
}
