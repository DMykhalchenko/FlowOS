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
// #10937 layer 7 — `UnconfirmedAfter`: how long the provider may keep answering «unknown» before the attempt is flagged for the host and the sweep stops asking (a platform-wide
// configuration value, one key for every studio, passed in like Grace). Null never flags, which is what a caller that does not configure it keeps.
public sealed record ReconcileStuckRefundsCommand(DateTimeOffset Now, TimeSpan Grace, int BatchSize = 200, TimeSpan? UnconfirmedAfter = null);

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
            {
                // #10905 — skipped every sweep until the stale-pending sweep expires the row; without a line the attempt looks like nothing is happening.
                _logger.LogWarning(
                    "Refund attempt {AttemptId} (original {OriginalId}, tenant {TenantId}, rail {Rail}) not reconciled: its order {OrderId} was not found.",
                    attempt.Id, attempt.RefundOfPaymentId?.Value, attempt.TenantId.Value, attempt.Provider, attempt.OrderId);
                await FlagIfOverdueAsync(attempt, command, cancellationToken).ConfigureAwait(false);
                continue;
            }

            // #5054 — asked of the rail that took the money, read off the ATTEMPT rather than the original:
            // CreateRefundAttempt copies the charge's Provider onto the refund row, so this is answerable
            // even on the path above where the original could not be loaded. Asking the wrong provider
            // returns "no such transaction", which is indistinguishable from a genuinely rejected refund —
            // so a rail with no implementation is SKIPPED, never guessed at. Skipped rather than thrown:
            // this is a batch, and throwing would abandon every remaining row behind one unsupported one.
            //
            // LOGGED at Warning, and the level is the point. "Skipped" does not mean "waits patiently for an implementation": until #10905 (H3) the
            // expiry sweep reaped this very row to Expired inside its 24h TTL; it no longer touches a refund attempt (its outcome is unknown, the money may
            // have left), so the row now stays Pending until the rail answers or the host acts. Meanwhile it holds the order's single
            // uq_payments_pending_refund slot, so every retry answers payment.refund_already_pending. A silent skip would make a client's un-refunded
            // money look like nothing happening at all.
            var refundProvider = _refundProviders.For(attempt.Provider);
            if (refundProvider is null)
            {
                _logger.LogWarning(
                    "Refund attempt {PaymentId} (order {OrderId}, rail {Rail}) has no refund provider — "
                    + "left Pending, logged by every sweep until it is flagged unconfirmed; it holds the order's pending-refund slot and must be refunded out of band.",
                    attempt.Id, attempt.OrderId, attempt.Provider);
                await FlagIfOverdueAsync(attempt, command, cancellationToken).ConfigureAwait(false);
                continue;
            }

            // #5070 — read BEFORE the provider call now, not only inside the confirmation branch, because
            // one rail's answer cannot be interpreted without it. LiqPay's status endpoint answers about
            // the CHARGE (it publishes no per-refund record at all), so its `reversed` names this attempt
            // only when nothing else on the charge could account for it. That is a ledger question, and
            // this is where the ledger is.
            //
            // For the attribution ONLY, and deliberately not shared with the IsFullyRefunded check in
            // ApplyRefundResultAsync: that one runs again on a #5064 concurrency retry, against rows
            // reloaded after another writer won, so it must read its own list rather than a snapshot taken
            // before the provider call.
            //
            // Skipped entirely when the charge row could not be loaded, which is also the only case where
            // the read would be wasted: `AlreadyRefunded` needs `original`, so with none there is nothing
            // to compute and no query to justify.
            IReadOnlyList<Payment> settlements = original is null
                ? []
                : await _payments.GetByOrderAsync(attempt.OrderId, attempt.TenantId, cancellationToken).ConfigureAwait(false);

            // False whenever the charge row could not be loaded: an attribution that cannot be computed is
            // not an attribution, and the rail that reads this leaves the row Unknown for the next sweep
            // rather than confirming a refund on a charge it knows nothing about.
            var isSoleRefundOfEntireCharge = original is not null
                && RefundLedger.AlreadyRefunded(original, settlements) == 0
                && attempt.AmountKopecks >= original.ReceivedKopecks;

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
                attempt.ProviderOrderRef,
                isSoleRefundOfEntireCharge);

            // GUARDED for the same reason the no-provider branch above is, and it was not: the handler's
            // own rule is that one bad row must not abandon the rest of the batch, but the provider call
            // sat outside it. IPaymentProviderCredentialResolver.ResolveAsync THROWS —
            // payment.provider_not_connected for a Disconnected connection, and for a missing connection
            // row at all in Staging/Production — and Decrypt throws on a key it cannot read.
            //
            // #5064 — the claim this guard was ORIGINALLY written against no longer holds, and is
            // corrected here rather than left to mislead: this loop used to commit once at the end via a
            // single trailing SaveChangesAsync, so one throwing row discarded every OTHER row's
            // already-applied transition in the same pass. CommitRefundOutcomeAsync below now commits
            // PER ROW, so an uncaught throw here no longer loses anyone else's commit. What it still
            // costs is PASSES, not commits: GetStuckRefundsAsync orders oldest-first, and an uncaught
            // throw here would still exit the `foreach` for this tick — every row behind the thrower
            // waits for the next sweep. The guard stays for that narrower, still-real reason.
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
                await FlagIfOverdueAsync(attempt, command, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (result.Outcome is RefundOutcome.Unknown)
            {
                // Still unresolved — the next sweep tries again. Not counted as resolved, and nothing was
                // mutated, so no save needed for this row at all.
                //
                // #5070 — BUT SAID OUT LOUD, at the same level and for the same reason the no-provider branch above is. Unknown used to be the rare
                // answer; on the LiqPay rail it is now the usual one, because a status endpoint that answers about the charge can confirm only a sole full
                // reversal and can never reject anything. So a client's un-refunded money sits here — holding the order's single
                // uq_payments_pending_refund slot, so every retry answers payment.refund_already_pending — until the provider answers or the host settles
                // it by hand. (Until #10905 H3 the expiry sweep reaped it to Expired inside 24h; it no longer does, because an expired refund attempt freed
                // the slot for a second refund and hid the money that may already have left.) Without this line it is silence that looks exactly like
                // nothing happening.
                _logger.LogWarning(
                    "Refund attempt {PaymentId} (order {OrderId}, rail {Rail}) came back unresolved — "
                    + "the provider cannot confirm it; it stays Pending, is retried by every sweep until it is flagged unconfirmed, and holds the order's pending-refund slot "
                    + "until the provider answers or the host settles it by hand.",
                    attempt.Id, attempt.OrderId, attempt.Provider);

                await FlagIfOverdueAsync(attempt, command, cancellationToken).ConfigureAwait(false);

                continue;
            }

            if (await CommitRefundOutcomeAsync(attempt, original, result, command.Now, cancellationToken).ConfigureAwait(false))
                resolved++;
        }

        return resolved;
    }

    // #10937 layer 7 / #12415 — an attempt nobody has an answer for, for as long as the limit allows, is no longer waited out, whatever kept the answer away (the provider said «unknown», the read
    // threw, there is no order or no rail to ask): it is flagged, the host's row asks them to check the provider's cabinet, and the sweep stops asking (the filter reads the flag). The attempt
    // stays Pending and keeps the order's refund slot, because the money may already have left.
    private async Task FlagIfOverdueAsync(Payment attempt, ReconcileStuckRefundsCommand command, CancellationToken cancellationToken)
    {
        if (command.UnconfirmedAfter is not { } limit || command.Now - attempt.CreatedAt < limit)
            return;

        // A flag that cannot be written must not abandon the rows behind this one, and must not ride along with their saves.
        try
        {
            await FlagUnconfirmedAsync(attempt, command.Now, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Refund attempt {PaymentId} could not be flagged as unconfirmed; left for the next sweep.", attempt.Id);
            _payments.DiscardUnsaved();
        }
    }

    private async Task FlagUnconfirmedAsync(Payment attempt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        attempt.MarkRefundUnconfirmed(now);

        // A lost race means a webhook or the host's own action moved the row: nothing to flag, the next sweep reads its new state.
        if (!await _payments.TrySaveConcurrentlyAsync(attempt, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogInformation(
                "Refund attempt {PaymentId} (order {OrderId}, tenant {TenantId}) changed while it was being flagged as unconfirmed; left for the next sweep.",
                attempt.Id, attempt.OrderId, attempt.TenantId.Value);
            return;
        }

        _logger.LogWarning(
            "Refund attempt {PaymentId} (original {OriginalId}, order {OrderId}, tenant {TenantId}, rail {Rail}) was not confirmed by the provider within the configured time: flagged for the host, no longer asked about.",
            attempt.Id, attempt.RefundOfPaymentId?.Value, attempt.OrderId, attempt.TenantId.Value, attempt.Provider);
    }

    /// <returns>true when this call (first attempt or one retry) committed the outcome.</returns>
    private async Task<bool> CommitRefundOutcomeAsync(
        Payment attempt, Payment? original, RefundResult result, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var touched = await ApplyRefundResultAsync(attempt, original, result, now, cancellationToken).ConfigureAwait(false);

        if (await _payments.TrySaveConcurrentlyAsync(touched, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogInformation(
                "Refund attempt {PaymentId} (original {OriginalId}, order {OrderId}, tenant {TenantId}, rail {Rail}) was re-queried and resolved as {Outcome}, failure code {FailureCode}: attempt {AttemptStatus}, original {OriginalStatus}.",
                attempt.Id, original?.Id, attempt.OrderId, attempt.TenantId.Value, attempt.Provider, result.Outcome, result.FailureCode, attempt.Status, original?.Status);
            return true;
        }

        // #5064 — this sweep is AUTHORITATIVE, not a presumption: `result` came from a REAL provider
        // status query, the same kind of fact a webhook carries — the same reasoning
        // ReconcileMonobankInvoicesHandler's CommitSettlementAsync already uses. A lost race must
        // therefore reload and reapply the SAME already-known result once, never just skip-and-log —
        // skipping would let a local PRESUMPTION (PaymentExpiryWorker reaping this row to Expired; its
        // own GetStalePendingAsync carries no Kind filter, so a stuck refund attempt is fair game for it)
        // permanently shadow a confirmed refund. And "permanently" is not hyperbole: GetStuckRefundsAsync
        // filters `Status == Pending`, so once this row is no longer Pending it drops out of this sweep's
        // own query and is never re-queried again.
        var reloadedAttempt = await _payments.FindAsync(attempt.Id, attempt.TenantId, cancellationToken).ConfigureAwait(false);
        if (reloadedAttempt is null || !reloadedAttempt.IsSettleable)
            return false; // gone, or already resolved by another writer — nothing left to reapply.

        var reloadedOriginal = original is null
            ? null
            : await _payments.FindAsync(original.Id, original.TenantId, cancellationToken).ConfigureAwait(false);

        var retryTouched = await ApplyRefundResultAsync(reloadedAttempt, reloadedOriginal, result, now, cancellationToken).ConfigureAwait(false);

        if (!await _payments.TrySaveConcurrentlyAsync(retryTouched, cancellationToken).ConfigureAwait(false))
        {
            // Bounded to one retry. A third writer squeezing into this exact window is left to the NEXT
            // sweep tick — this row is still whatever the second winner left it as, and the sweep itself
            // is the retry mechanism at that point.
            _logger.LogWarning(
                "Refund attempt {PaymentId} lost the concurrency race twice while being resolved as {Outcome}; left for the next sweep tick.",
                attempt.Id, result.Outcome);
            return false;
        }

        _logger.LogInformation(
            "Refund attempt {PaymentId} (order {OrderId}, tenant {TenantId}, rail {Rail}) was re-queried and resolved as {Outcome} (after one concurrency retry): attempt {AttemptStatus}.",
            attempt.Id, attempt.OrderId, attempt.TenantId.Value, attempt.Provider, result.Outcome, reloadedAttempt.Status);
        return true;
    }

    private async Task<List<Payment>> ApplyRefundResultAsync(
        Payment attempt, Payment? original, RefundResult result, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var touched = new List<Payment> { attempt };

        switch (result.Outcome)
        {
            case RefundOutcome.ConfirmedSuccess:
                attempt.MarkRefundConfirmed(now);
                if (original is not null)
                {
                    // `attempt` already transitioned to Completed above, and EF's change tracker returns
                    // the same tracked instance for it here (one DbContext, one unit of work), so
                    // RefundLedger sees the just-confirmed amount without a fresh read.
                    var settlements = await _payments
                        .GetByOrderAsync(attempt.OrderId, attempt.TenantId, cancellationToken).ConfigureAwait(false);
                    // Guarded against `original` already being Refunded (another attempt fully refunded
                    // it between this handler's read and a retry re-application) — same reasoning as
                    // SettleRefundCommand's own guard: MarkRefunded throws on a row that isn't
                    // Completed/Accepted/RefundOwed, and a retry must not let attempt's OWN valid
                    // confirmation above go unsaved because a companion mutation it no longer needs is
                    // redundant.
                    if (RefundLedger.IsFullyRefunded(original, settlements) && original.Status is not PaymentStatus.Refunded)
                    {
                        original.MarkRefunded(attempt.Description, now);
                        touched.Add(original);
                    }
                }
                break;
            case RefundOutcome.ConfirmedRejected:
                attempt.MarkRefundRejected(string.IsNullOrWhiteSpace(result.FailureCode) ? "provider_rejected" : result.FailureCode, now);
                break;
        }

        return touched;
    }
}
