// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-069-A (#3419) ruling #6 — the query-before-retry half: a Refund-kind attempt whose provider outcome
// came back Unknown is never retried inline (SettleRefundHandler). This resolves it later by asking the
// provider's status endpoint, applying the same transitions SettleRefundHandler would have applied inline.
// `Grace` is passed in for the same reason ExpireStalePaymentsCommand's `Ttl` is: the domain has no opinion
// on how soon a provider settles an ambiguous call.
public sealed record ReconcileStuckRefundsCommand(DateTimeOffset Now, TimeSpan Grace, int BatchSize = 200);

public sealed class ReconcileStuckRefundsHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IRefundProvider _refundProvider;

    public ReconcileStuckRefundsHandler(IPaymentRepository payments, IOrderRepository orders, IRefundProvider refundProvider)
    {
        _payments = payments;
        _orders = orders;
        _refundProvider = refundProvider;
    }

    public async Task<int> HandleAsync(ReconcileStuckRefundsCommand command, CancellationToken cancellationToken)
    {
        var stuck = await _payments
            .GetStuckRefundsAsync(command.Now - command.Grace, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (stuck.Count == 0)
            return 0;

        var resolved = 0;

        foreach (var attempt in stuck)
        {
            // The tenant-scoped repository read is safe here even though the sweep itself is cross-tenant
            // (like GetStalePendingAsync/PaymentExpiryWorker): each row already carries its own TenantId,
            // and every subsequent read/write in this loop is scoped to THAT row's tenant, never crossing
            // into another's data.
            var original = attempt.RefundOfPaymentId is { } originalId
                ? await _payments.FindAsync(originalId, attempt.TenantId, cancellationToken).ConfigureAwait(false)
                : null;

            // #4544 — the order names the party the charge ran through, and a status query must ask the
            // same provider account the refund was dispatched to (DEC-094 rule 1). A row whose order has
            // gone is left for the next sweep rather than queried against the venue as a guess: asking the
            // wrong account returns "no such transaction", which reads exactly like a rejected refund.
            var order = await _orders.FindAsync(attempt.OrderId, attempt.TenantId, cancellationToken).ConfigureAwait(false);
            if (order is null)
                continue;

            var result = await _refundProvider
                .CheckStatusAsync(order.Payee, original?.ProviderOrderRef ?? attempt.ProviderOrderRef, cancellationToken)
                .ConfigureAwait(false);

            switch (result.Outcome)
            {
                case RefundOutcome.ConfirmedSuccess:
                    attempt.MarkRefundConfirmed(command.Now);
                    if (original is not null)
                    {
                        // `attempt` already transitioned to Completed above, and EF's change tracker
                        // returns the same tracked instance for it here (one DbContext, one unit of work),
                        // so RefundLedger sees the just-confirmed amount without a fresh read.
                        var settlements = await _payments
                            .GetByOrderAsync(attempt.OrderId, attempt.TenantId, cancellationToken).ConfigureAwait(false);
                        if (RefundLedger.IsFullyRefunded(original, settlements))
                            original.MarkRefunded(attempt.Description, command.Now);
                    }
                    resolved++;
                    break;
                case RefundOutcome.ConfirmedRejected:
                    attempt.MarkRefundRejected(result.FailureCode ?? "provider_rejected", command.Now);
                    resolved++;
                    break;
                case RefundOutcome.Unknown:
                    // Still unresolved — the next sweep tries again. Not counted as resolved.
                    break;
            }
        }

        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return resolved;
    }
}
