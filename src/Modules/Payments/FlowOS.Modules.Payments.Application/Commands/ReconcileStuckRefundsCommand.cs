// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.Extensions.Logging;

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
    private readonly IRefundProviderRegistry _refundProviders;
    private readonly ILogger<ReconcileStuckRefundsHandler> _logger;

    public ReconcileStuckRefundsHandler(IPaymentRepository payments, IOrderRepository orders,
        IRefundProviderRegistry refundProviders, ILogger<ReconcileStuckRefundsHandler> logger)
    {
        _payments = payments;
        _orders = orders;
        _refundProviders = refundProviders;
        _logger = logger;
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

            // #5054 — asked of the rail that took the money, read off the ATTEMPT rather than the original:
            // CreateRefundAttempt copies the charge's Provider onto the refund row, so this is answerable
            // even on the path above where the original could not be loaded. Asking the wrong provider
            // returns "no such transaction", which is indistinguishable from a genuinely rejected refund —
            // so a rail with no implementation is SKIPPED, never guessed at. Skipped rather than thrown:
            // this is a batch, and throwing would abandon every remaining row behind one unsupported one.
            //
            // LOGGED at Warning, and the level is the point. "Skipped" does not mean "waits patiently for
            // an implementation": GetStalePendingAsync filters on Status and CreatedAt with NO Kind
            // filter, so PaymentExpiryWorker reaps this very row to Expired inside its 24h TTL, and the
            // sweep never sees it again. Until then it also holds the order's single
            // uq_payments_pending_refund slot, so every retry answers payment.refund_already_pending.
            // A silent skip would make a client's un-refunded money look like nothing happening at all.
            var refundProvider = _refundProviders.For(attempt.Provider);
            if (refundProvider is null)
            {
                _logger.LogWarning(
                    "Refund attempt {PaymentId} (order {OrderId}, rail {Rail}) has no refund provider — "
                    + "left unresolved; it will be expired by the stale-pending sweep and must be refunded out of band.",
                    attempt.Id, attempt.OrderId, attempt.Provider);
                continue;
            }

            // #5057 — ASKED ABOUT THE ATTEMPT, not about the charge. This used to pass the original's
            // reference, which names the invoice: monobank returns every cancellation of an invoice in one
            // cancelList, so with two refunds outstanding the answer was whichever entry came first. The
            // attempt's own reference is already unique ({charge}:refund:{guid}) and is what went out as
            // extRef, so it is the only thing that identifies THIS refund.
            //
            // ChargeProviderReference falls back to null when the original row could not be loaded, and a
            // rail that needs it answers Unknown rather than asking about the wrong thing — the row waits
            // for the next sweep instead of being settled on a guess.
            var reference = new RefundReference(
                order.Payee,
                original?.ProviderOrderRef ?? attempt.ProviderOrderRef,
                original?.MonobankInvoiceId?.Value,
                attempt.ProviderOrderRef);

            // GUARDED for the same reason the no-provider branch above is, and it was not: the handler's
            // own rule is that one bad row must not abandon the rest of the batch, but the provider call
            // sat outside it. IPaymentProviderCredentialResolver.ResolveAsync THROWS —
            // payment.provider_not_connected for a Disconnected connection, and for a missing connection
            // row at all in Staging/Production — and Decrypt throws on a key it cannot read. With the
            // single SaveChangesAsync after the loop, one such row discarded every MarkRefundConfirmed
            // already applied to earlier rows in the same pass. And GetStuckRefundsAsync orders
            // oldest-first, so a row that throws on every tick blocked every row behind it until the
            // stale-pending reaper took it 24h later.
            //
            // A cancellation is NOT swallowed: a worker being stopped must stop, and the provider's own
            // internal timeout already comes back as Unknown rather than as an exception.
            RefundResult result;
            try
            {
                result = await refundProvider.CheckStatusAsync(reference, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex,
                    "Refund attempt {PaymentId} (order {OrderId}, rail {Rail}) could not be queried — left unresolved for the next sweep.",
                    attempt.Id, attempt.OrderId, attempt.Provider);
                continue;
            }

            var touched = new List<Payment> { attempt };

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
                        {
                            original.MarkRefunded(attempt.Description, command.Now);
                            touched.Add(original);
                        }
                    }
                    break;
                case RefundOutcome.ConfirmedRejected:
                    attempt.MarkRefundRejected(result.FailureCode ?? "provider_rejected", command.Now);
                    break;
                case RefundOutcome.Unknown:
                    // Still unresolved — the next sweep tries again. Not counted as resolved, and nothing
                    // was mutated, so no save needed for this row at all.
                    continue;
            }

            // #5064 — COMMITTED PER ROW, not once at the end of the batch: a single trailing SaveChanges
            // would roll back every OTHER row this tick resolved along with the one that lost its race.
            // Payment now carries an xmin concurrency token, so PaymentExpiryWorker (or another
            // authoritative writer) settling `original` between our read and this write is caught cleanly
            // instead of silently overwritten. A presumption-checking sweep, like ReconcileMonobankInvoicesHandler:
            // skip and log, never reload-and-retry — the next tick re-queries this row's true state.
            if (await _payments.TrySaveConcurrentlyAsync(touched, cancellationToken).ConfigureAwait(false))
            {
                resolved++;
            }
            else
            {
                _logger.LogInformation(
                    "Refund attempt {PaymentId} was re-queried as {Outcome}, but another writer settled a row in the same commit first; left as that writer settled it.",
                    attempt.Id, result.Outcome);
            }
        }

        return resolved;
    }
}
