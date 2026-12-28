// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-069-A (#3419) — the host-facing entry point that calls the real provider refund API, distinct from
// RefundPaymentCommand (which stays the manual/no-provider-call path, ruling #5).
public sealed record SettleRefundCommand(
    TenantId TenantId,
    ConnectionOwner ActingParty,
    PaymentId OriginalPaymentId,
    // Null = the original row's full remaining refundable amount.
    long? AmountKopecks,
    string Reason);

public sealed class SettleRefundHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IRefundProviderRegistry _refundProviders;
    private readonly ILogger<SettleRefundHandler>? _logger;
    private readonly TimeProvider _clock;

    public SettleRefundHandler(
        IPaymentRepository payments, IOrderRepository orders, IRefundProviderRegistry refundProviders, ILogger<SettleRefundHandler>? logger = null,
        TimeProvider? clock = null)
    {
        _payments = payments;
        _orders = orders;
        _refundProviders = refundProviders;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<Payment> HandleAsync(SettleRefundCommand command, CancellationToken cancellationToken)
    {
        // #12069 — «Зарахувати» (CreditLateSettlement) and a refund of the same row decide on the same RefundOwed row: under the order's lock, taken
        // before the first tracked read, one of them sees what the other committed. Without it a credit could read «no refund pending», this handler
        // could then save its Pending attempt (a NEW row, so the credit's row version never moves), and both would go through — the money back and
        // the seat or membership kept. The lock is released by the Pending attempt's save below, before the provider is called.
        var orderId = await _payments.FindOrderIdAsync(command.OriginalPaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");
        await _orders.LockOrderAsync(command.TenantId, orderId, cancellationToken).ConfigureAwait(false);

        Payment attempt;
        Payment original;
        Order order;
        long alreadyRefunded;
        long amount;
        IRefundProvider refundProvider;
        DateTimeOffset now;
        try
        {
            (attempt, original, order, alreadyRefunded, amount, refundProvider, now) = await DecideAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // A refusal before the attempt is saved: the lock and what the unit read are dropped, so a caller whose scope outlives this command (an
            // outbox drain batch) does not carry the lock into its next save.
            await _orders.AbandonUnitOfWorkAsync().ConfigureAwait(false);
            throw;
        }

        return await SendAsync(command, attempt, original, order, alreadyRefunded, amount, refundProvider, now, cancellationToken).ConfigureAwait(false);
    }

    private async Task<(Payment Attempt, Payment Original, Order Order, long AlreadyRefunded, long Amount, IRefundProvider Provider, DateTimeOffset Now)> DecideAsync(
        SettleRefundCommand command, CancellationToken cancellationToken)
    {
        var original = await _payments.FindAsync(command.OriginalPaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        // INV-PAY-040 (#9066) — checked before any row is written: the refund goes out through the payee's
        // credential, so only the payee may ask for it.
        var order = await _orders.FindAsync(original.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.order_not_found");
        order.EnsureActedOnBy(command.ActingParty);

        if (original.Status is not PaymentStatus.RefundOwed)
            throw new InvalidOperationException(DomainErrorCodes.Payment.RefundRequiresRefundOwed);

        var settlements = await _payments.GetByOrderAsync(original.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);

        // Ruling #4, application-layer half of the idempotency guard — the DB partial unique index
        // (uq_payments_pending_refund) is the authoritative one; this is the friendly-error fast path
        // that avoids round-tripping to the provider only to fail on insert.
        if (settlements.Any(p => p.Kind is SettlementKind.Refund && p.Status is PaymentStatus.Pending))
            throw new InvalidOperationException(DomainErrorCodes.Payment.RefundAlreadyPending);

        // Ruling #1 — "remaining" is derived from the ledger, never stored (see RefundLedger).
        var alreadyRefunded = RefundLedger.AlreadyRefunded(original, settlements);
        var remaining = original.RefundDueKopecks - alreadyRefunded;
        var amount = command.AmountKopecks ?? remaining;

        if (amount <= 0 || amount > remaining)
            throw new InvalidOperationException("payment.refund_amount_invalid");

        // #5054 — the rail is decided by the charge being reversed, and it is decided HERE, before any row
        // is written. DEC-094 rule 1: a refund goes back through the connection that took the money, and
        // Payment.Provider is where that is recorded ("refund dispatch must read THIS field"). Until this
        // check existed, the single registered implementation was used for every rail, so a monobank
        // charge was refunded through LiqPay carrying a monobank invoice reference.
        //
        // Before the Pending attempt is saved, deliberately. A row written first and refused afterwards
        // would be a Pending refund nothing can ever settle — it holds the uq_payments_pending_refund
        // slot against a later, working attempt, and a Pending payment blocks credential rotation
        // tenant-wide (INV-PAY-012). Refusing early costs the caller an error and costs the ledger
        // nothing.
        var refundProvider = _refundProviders.For(original.Provider)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.RefundProviderUnsupported);

        var now = _clock.GetUtcNow();
        var providerOrderRef = $"{original.ProviderOrderRef}:refund:{Guid.NewGuid():N}";
        var attempt = Payment.CreateRefundAttempt(command.TenantId, original.OrderId, original, amount,
            providerOrderRef, command.Reason, now);

        // Saved Pending BEFORE the provider call: a query-then-insert idempotency check has a TOCTOU
        // window that only the DB constraint closes, so this row — and the constraint it lands on — is
        // the authoritative guard against a concurrent second attempt (ruling #4). Ruling #4's third layer
        // is the provider-side idempotency key, and which reference plays that role is the RAIL's answer,
        // not this handler's (#5057): LiqPay matches a refund to the charge by our order reference, while
        // monobank keys on the attempt's own extRef against its invoice. Both are on the RefundReference
        // built below.
        await _payments.AddAsync(attempt, cancellationToken).ConfigureAwait(false);
        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return (attempt, original, order, alreadyRefunded, amount, refundProvider, now);
    }

    private async Task<Payment> SendAsync(SettleRefundCommand command, Payment attempt, Payment original, Order order, long alreadyRefunded, long amount,
        IRefundProvider refundProvider, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // #10905 — the row exists Pending BEFORE the provider is called; if the call then throws, this line is the only trace of why a refund
        // attempt sits Pending (and holds the pending-refund slot) with no outcome.
        _logger?.LogInformation(
            "Refund attempt {AttemptId} for payment {OriginalPaymentId} (order {OrderId}, tenant {TenantId}, rail {Provider}) saved Pending: {Amount} of {Charge} kopecks, ref {ProviderOrderRef}, requested by {ActingParty} ({Reason}).",
            attempt.Id, original.Id, original.OrderId, command.TenantId.Value, original.Provider, amount, original.AmountKopecks, attempt.ProviderOrderRef, command.ActingParty, command.Reason);

        // #4544 — through the order's payee, the party the charge itself ran through (DEC-094 rule 1).
        // #5057 — the rail picks the field it needs off this rather than being handed LiqPay's. The invoice
        // id is read from the ORIGINAL charge (a refund row never carries one, deliberately: two rows
        // sharing an invoice id would break FindByMonobankInvoiceIdAsync, which the callback path uses to
        // find the payment an invoice belongs to), and the attempt's own reference goes out as monobank's
        // extRef so the status sweep can find this cancellation and not a sibling's.
        //
        // #5070 — the last field is for the STATUS re-query and is passed here for completeness: nothing
        // on the refund path reads it, because a refund request's own answer needs no attribution.
        var reference = new RefundReference(
            order.Payee, original.ProviderOrderRef, original.MonobankInvoiceId?.Value, attempt.ProviderOrderRef,
            IsSoleRefundOfEntireCharge: alreadyRefunded == 0 && amount >= original.ReceivedKopecks);

        var result = await refundProvider.RefundAsync(reference, amount, cancellationToken)
            .ConfigureAwait(false);

        ApplyRefundOutcome(attempt, original, alreadyRefunded, amount, result, command.Reason, now);

        // #10905 — what the provider answered and what became of both rows. Unknown leaves the attempt Pending for the reconciler; ConfirmedRejected
        // stores the failure code on the attempt only.
        _logger?.LogInformation(
            "Refund attempt {AttemptId} for payment {OriginalPaymentId} (order {OrderId}, tenant {TenantId}, rail {Provider}): provider outcome {Outcome}, failure code {FailureCode}; attempt {AttemptStatus}, original {OriginalStatus}.",
            attempt.Id, original.Id, original.OrderId, command.TenantId.Value, original.Provider, result.Outcome, result.FailureCode, attempt.Status, original.Status);

        // #5064 — Payment now carries an xmin concurrency token: PaymentExpiryWorker or another
        // authoritative writer can settle `original` between our read above and this write. The provider
        // call already happened and cannot be safely repeated, so a lost race here reloads BOTH rows and
        // reapplies the SAME already-known result once — never re-decides anything, only re-persists a
        // fact this handler already has. `attempt` itself is a freshly-minted row nobody else knows the
        // ref of, so in practice only `original` ever actually races.
        if (!await _payments.TrySaveConcurrentlyAsync([attempt, original], cancellationToken).ConfigureAwait(false))
        {
            var reloadedAttempt = await _payments.FindAsync(attempt.Id, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("payment.not_found");
            var reloadedOriginal = await _payments.FindAsync(original.Id, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("payment.not_found");

            // #5064 — ApplyRefundOutcome's own guards make this safe to reapply unconditionally: it never
            // throws for "already applied by someone else" (MarkRefundConfirmed/MarkRefundRejected no-op
            // via IsSettleable, and original.MarkRefunded is skipped once original is already Refunded).
            // A PREVIOUS version of this retry wrapped the call in try/catch and returned the reloaded
            // (but unsaved) attempt on any InvalidOperationException — silently reporting a Completed
            // attempt the database still held as Pending, because the provider-confirmed
            // MarkRefundConfirmed had already applied in memory before the unrelated MarkRefunded throw
            // discarded the whole re-application. Fixed at the source (the guard below) rather than
            // papered over here.
            //
            // Guarded on IsSettleable, same as ProcessLiqPayCallbackCommand's own retry: our whole
            // transaction (both rows) rolled back on the lost race, so a fresh reload is normally
            // Pending/RefundOwed again and safe to reapply — but if the reload instead shows `attempt`
            // already resolved (a genuinely concurrent second SettleRefund call, or a replay), reapplying
            // MarkRefundConfirmed/MarkRefundRejected a second time would throw `payment.invalid_transition`
            // on a row that is, in fact, already correctly settled. Skipping in that case reports the
            // truth instead of crashing on a re-application nobody needs.
            if (reloadedAttempt.IsSettleable)
                ApplyRefundOutcome(reloadedAttempt, reloadedOriginal, alreadyRefunded, amount, result, command.Reason, now);

            _logger?.LogWarning(
                "Refund attempt {AttemptId} for payment {OriginalPaymentId} (tenant {TenantId}) lost a concurrency race after the provider answered {Outcome}; reapplied to the reloaded rows (attempt {AttemptStatus}, original {OriginalStatus}).",
                attempt.Id, original.Id, command.TenantId.Value, result.Outcome, reloadedAttempt.Status, reloadedOriginal.Status);

            if (!await _payments.TrySaveConcurrentlyAsync([reloadedAttempt, reloadedOriginal], cancellationToken).ConfigureAwait(false))
            {
                _logger?.LogError(
                    "Refund attempt {AttemptId} for payment {OriginalPaymentId} (tenant {TenantId}): the provider answered {Outcome} but the result could not be saved after a retry; the attempt stays as the database holds it.",
                    attempt.Id, original.Id, command.TenantId.Value, result.Outcome);
                throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);
            }

            return reloadedAttempt;
        }

        return attempt;
    }

    private static void ApplyRefundOutcome(
        Payment attempt, Payment original, long alreadyRefunded, long amount, RefundResult result, string reason, DateTimeOffset now)
    {
        switch (result.Outcome)
        {
            case RefundOutcome.ConfirmedSuccess:
                attempt.MarkRefundConfirmed(now);
                // No PartiallyRefunded status (ruling #1): the original row stays RefundOwed until the
                // ledger, recomputed with THIS attempt's confirmed amount included, shows nothing left.
                //
                // #5064 — guarded against `original` already being Refunded (another attempt fully
                // refunded it between this handler's read and a retry re-application): MarkRefunded throws
                // `payment.refund_requires_completed` on a row that isn't Completed/Accepted/RefundOwed,
                // and a retry must never let attempt's OWN valid confirmation (just above) go unsaved
                // because a companion mutation it no longer needs to make turned out to be redundant.
                if (alreadyRefunded + amount >= original.RefundDueKopecks && original.Status is not PaymentStatus.Refunded)
                    original.MarkRefunded(reason, now);
                break;
            case RefundOutcome.ConfirmedRejected:
                attempt.MarkRefundRejected(string.IsNullOrWhiteSpace(result.FailureCode) ? "provider_rejected" : result.FailureCode, now);
                break;
            case RefundOutcome.Unknown:
                // Ruling #6 — never retried inline and never guessed into a status. The row stays Pending
                // for RefundReconciliationWorker to resolve via CheckStatusAsync.
                break;
        }
    }
}
