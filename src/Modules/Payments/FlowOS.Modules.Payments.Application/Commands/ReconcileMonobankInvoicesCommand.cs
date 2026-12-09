// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #5053 — the query-before-timeout half of the monobank rail, and the sibling of
// ReconcileStuckRefundsHandler (DEC-069-A) and of the Platform rail's ResolveStuckChargeHandler (#3216).
//
// Two holes, one shape. The Acquiring doc says the invoice webhook fires on every status change «окрім
// статусу expired» — so `expired` is the one outcome a callback can NEVER deliver, and until this existed
// the handler's expired branch was unreachable code. And monobank makes at most three delivery attempts,
// after which a swallowed callback is simply gone. Both left the row to PaymentExpiryWorker's LOCAL clock,
// which presumes abandonment after 24h with no provider confirmation — while MonobankApiClient sends
// validity = 3600, so the invoice is dead at monobank 23 hours before FlowOS acts, and INV-PAY-012 blocks
// credential rotation payee-wide for the whole of that window on a payment that can no longer complete.
// Worse in the lost-callback case: a payment that actually SUCCEEDED is presumed abandoned, silently.
//
// The answer is a READ-ONLY status query — it cannot move money, so retrying it is always safe — fed
// through the SAME whitelist the webhook uses (MonobankInvoiceStatus), so the two paths cannot drift.
//
// `Grace` and `MaxAge` are passed in for the same reason ExpireStalePaymentsCommand's `Ttl` and
// ReconcileStuckRefundsCommand's `Grace` are: the domain has no opinion on how long a checkout may take,
// the providers do, and the caller is the one configured with their windows.
//
// #5073 — the two together are a WINDOW, and `MaxAge` is the half that bounds a poison row. A row that
// fails its outbound call on every tick — a permanently-revoked credential is the clean example — stays
// Pending and stays at the HEAD of an OrderBy(CreatedAt) batch, so it reoccupies a slot on every tick
// afterwards. Say the precondition out loud, because it is easy to read this as worse than it is: the
// per-row catch below means ONE such row costs a wasted call and nothing else — every other row in the
// batch is still processed. Starvation begins only once MORE THAN BatchSize rows are permanently
// failing, at which point the batch is entirely poison and no younger row is ever reached. (So this
// bound is also why BatchSize must not be shrunk casually: a smaller batch reaches that threshold with
// fewer bad rows.)
//
// Nothing here ended that: what did was PaymentExpiryWorker's Ttl flipping the row out of Pending 24h
// in, which is a private constant in a different worker, in a different file, that neither file named.
// The bound is now this sweep's own and is stated where the sweep is, so changing that worker's Ttl for
// its own unrelated reasons can no longer silently change this handler's behaviour.
//
// BatchSize is 50, not the 200 the sibling sweeps use, because this is the only one of them that makes an
// outbound call PER ROW. The status query carries a 10-second deadline (MonobankApiClient), so a monobank
// that is refusing every connection still costs at most ~8 minutes — inside the worker's 15-minute tick and
// well inside the staleness threshold its /health/deep check watches. At 200 the same outage would run ~33
// minutes, overrun the tick, and flip the worker Unhealthy exactly when the provider is the thing that is
// broken. Rows past the batch are not lost, only deferred: the query orders by CreatedAt, so the next tick
// starts where this one stopped.
public sealed record ReconcileMonobankInvoicesCommand(DateTimeOffset Now, TimeSpan Grace, TimeSpan MaxAge, int BatchSize = 50)
{
    // `Grace` and `MaxAge` are adjacent, interchangeable TimeSpans, and swapping them at a call site
    // compiles. The result would be an INVERTED window — createdBefore earlier than createdNotBefore — so
    // the query matches nothing, HandleAsync returns 0 before it logs anything, and monobank
    // reconciliation is silently and completely off while looking exactly like "nothing is stuck". That
    // is the failure this whole handler exists to end, so it refuses to be constructed that way rather
    // than waiting for somebody to notice a sweep that settles zero rows forever.
    public TimeSpan MaxAge { get; } = MaxAge > Grace
        ? MaxAge
        : throw new ArgumentOutOfRangeException(
            nameof(MaxAge), MaxAge,
            $"MaxAge must be greater than Grace ({Grace}); the window would otherwise be inverted and match nothing.");
}

// #5887 — the sibling of ReconcileMonobankInvoicesCommand above, but for QueuedMonobankCallback
// rows rather than stuck Payment rows: no Grace half, because a queued callback should be retried
// EVERY tick (there is no equivalent of "give the checkout a moment to finish" to wait out — the
// credential either resolves or it doesn't), only MaxAge, bounding how long a permanently-departed
// payee's queue entry is retried before it is dropped as Expired.
public sealed record ReplayQueuedMonobankCallbacksCommand(DateTimeOffset Now, TimeSpan MaxAge, int BatchSize = 50);

public enum FailedPaymentCheck
{
    StillFailed,
    Superseded,
    Unknown,
}

public sealed class ReconcileMonobankInvoicesHandler
{
    private const string ReplayTrigger = "replay";

    // What one status query left behind.
    private enum Requery
    {
        Settled,
        Unchanged,
        Unanswered,
        Unrecorded,
    }

    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IMonobankApiClient _api;
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly IQueuedMonobankCallbackRepository _queuedCallbacks;
    private readonly ICredentialEncryptionService _encryption;
    private readonly IMonobankSignatureService _signature;
    private readonly SaveStoredPaymentMethodHandler _saveStoredPaymentMethod;
    private readonly ILogger<ReconcileMonobankInvoicesHandler> _logger;

    public ReconcileMonobankInvoicesHandler(
        IPaymentRepository payments, IOrderRepository orders, IMonobankApiClient api,
        IPaymentProviderCredentialResolver credentials, IQueuedMonobankCallbackRepository queuedCallbacks,
        ICredentialEncryptionService encryption, IMonobankSignatureService signature,
        SaveStoredPaymentMethodHandler saveStoredPaymentMethod, ILogger<ReconcileMonobankInvoicesHandler> logger)
    {
        _payments = payments;
        _orders = orders;
        _api = api;
        _credentials = credentials;
        _queuedCallbacks = queuedCallbacks;
        _encryption = encryption;
        _signature = signature;
        _saveStoredPaymentMethod = saveStoredPaymentMethod;
        _logger = logger;
    }

    // #5582 follow-up — the same query as ReconcileOneAsync below, pulled forward from the 15-minute
    // background sweep to the moment a payer actually retries. ResumeLiqPayCheckoutHandler can only ever
    // resume a LiqPay attempt (a monobank invoice's hosted page URL is not replayable — it exists only in
    // the MonobankInvoiceCreated event this repository does not replay), so a payer retrying a monobank
    // checkout they abandoned used to hit a dead end: the row stayed Pending, and nothing asked monobank
    // about it until this handler's own sweep got to it — up to ~85 minutes later (Grace + one tick), or
    // the 24h reaper on any tick this sweep's own MaxAge had already dropped it from. Same read, same
    // safety: it is read-only and idempotent regardless of how many times or how soon it is asked; unlike
    // the sweep it is not gated on Grace, because a payer pressing "pay" IS the signal that they are done
    // waiting on their own abandoned attempt — asking monobank a little earlier than the background sweep
    // would have costs nothing but one GET.
    /// <returns>
    /// true when the attempt under this reference is still genuinely live (still Pending after asking
    /// monobank, or there was nothing monobank-Pending to ask about — the caller must not open a second
    /// checkout in either case); false once the provider's own answer has moved it out of Pending, at
    /// which point a fresh checkout may be opened.
    /// </returns>
    public async Task<bool> ReconcileNowAsync(TenantId tenantId, string orderId, CancellationToken cancellationToken)
    {
        var order = await _orders.FindBySubjectRefAsync(tenantId, orderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
            return true;

        var settlements = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        var attempt = settlements.LastOrDefault(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, orderId));
        if (attempt is not { Status: PaymentStatus.Pending, Provider: PaymentProvider.Monobank })
            return attempt is { Status: PaymentStatus.Pending };

        await ReconcileOneAsync(attempt, DateTimeOffset.UtcNow, "checkout-resume", cancellationToken).ConfigureAwait(false);

        // Reload rather than trust `attempt`'s in-memory state: a lost concurrency race inside
        // ReconcileOneAsync applies the same provider fact to a RELOADED row, not to this instance.
        var refreshed = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        var current = refreshed.LastOrDefault(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, orderId));
        return current is { Status: PaymentStatus.Pending };
    }

    // #5723 — ReconcileNowAsync's "still live" boolean answers a DIFFERENT question than the one this
    // caller has: ResumeLiqPayCheckoutHandler asks "may a NEW checkout be opened", and for that question
    // Expired and Completed are the same answer (yes). PaymentReminderSweeper asks "did the client ever
    // finish paying", and for THAT question Expired and Completed are opposite answers — Expired is
    // precisely the outcome the abandoned-checkout reminder exists to react to (MonobankInvoiceStatus's
    // own doc comment: "the invoice's window closed with nobody paying"). Reusing ReconcileNowAsync's
    // bool made the sweeper read a live-reconciled Expired the same as a live-reconciled Completed and
    // silently skip the reminder — the invoice is always past its 3600s validity by the time this fires
    // (AbandonedDelay is 60 min), so this was not a corner case, it was the Monobank path every time.
    /// <returns>
    /// The order's most recent monobank-or-liqpay attempt, reloaded after asking monobank live for it
    /// when it was still a Pending Monobank row — the same live query <see cref="ReconcileNowAsync"/>
    /// forces before a checkout resume. Null when there is no such order, or no attempt against it.
    /// </returns>
    public async Task<Payment?> ReconcileAndReloadAsync(TenantId tenantId, string orderId, CancellationToken cancellationToken)
    {
        var order = await _orders.FindBySubjectRefAsync(tenantId, orderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
            return null;

        var settlements = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        var attempt = settlements.LastOrDefault(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, orderId));
        if (attempt is not { Status: PaymentStatus.Pending, Provider: PaymentProvider.Monobank })
            return attempt;

        await ReconcileOneAsync(attempt, DateTimeOffset.UtcNow, "reminder", cancellationToken).ConfigureAwait(false);

        var refreshed = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        return refreshed.LastOrDefault(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, orderId));
    }

    // #10905 (audit B2) — a Failed row is lapsed (seat released, membership purchase cancelled) after its grace
    // WITHOUT asking monobank, and the status sweep reads Pending only. A payer who retried on the SAME invoice,
    // whose `success` webhook was then lost, was charged with nothing finding it. The lapse sweep asks here first.
    // Read-only apart from the one transition it exists for: only a provider `success` is applied, and it is
    // applied by the same path a live `success` after a failure takes (Completed while FailureLapsedAt is null, #10908; RefundOwed after).
    /// <returns>
    /// <see cref="FailedPaymentCheck.StillFailed"/> when the provider confirms no payment (or nothing could be asked and
    /// the lapse may proceed as before, or no answer came and <paramref name="giveUp"/> says the row has waited past the
    /// sweep's bound); <see cref="FailedPaymentCheck.Superseded"/> when monobank reports success and the row has moved off
    /// Failed; <see cref="FailedPaymentCheck.Unknown"/> when the provider gave no usable answer or the write lost a race —
    /// the caller must not lapse on an unknown.
    /// </returns>
    public async Task<FailedPaymentCheck> CheckFailedAsync(Payment payment, bool giveUp, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (payment.Provider is not PaymentProvider.Monobank || payment.Kind is not SettlementKind.Charge)
            return FailedPaymentCheck.StillFailed;

        var query = await ResolveQueryAsync(payment, "lapse", cancellationToken).ConfigureAwait(false);
        if (query is not var (invoiceId, credential))
            return FailedPaymentCheck.StillFailed;

        var result = await _api
            .GetInvoiceStatusAsync(invoiceId.Value, credential.PlaintextCredential, cancellationToken)
            .ConfigureAwait(false);

        if (result is null)
        {
            // #12363 — a revoked token answers nothing on every tick: past the sweep's bound the row is closed, and a human is told where to look.
            if (giveUp)
            {
                _logger.LogError(
                    "Monobank never said whether invoice {InvoiceId} (payment {PaymentId}, order {OrderId}, tenant {TenantId}) was paid; closed as unpaid. Check the merchant cabinet.",
                    invoiceId.Value, payment.Id, payment.OrderId, payment.TenantId.Value);
                return FailedPaymentCheck.StillFailed;
            }

            _logger.LogWarning(
                "Monobank status query (lapse) for invoice {InvoiceId} (payment {PaymentId}, tenant {TenantId}) was inconclusive; the refused payment is not lapsed this tick.",
                invoiceId.Value, payment.Id, payment.TenantId.Value);
            return FailedPaymentCheck.Unknown;
        }

        if (result.Status is "failure" or "reversed" or "expired")
        {
            _logger.LogInformation(
                "Monobank invoice {InvoiceId} reports {Status} for refused payment {PaymentId} (tenant {TenantId}); nothing paid, the lapse proceeds.",
                invoiceId.Value, result.Status, payment.Id, payment.TenantId.Value);
            return FailedPaymentCheck.StillFailed;
        }

        // created / processing / hold: a retry on the same invoice is IN FLIGHT, and an unrecognised word says nothing — lapsing now would release the seat
        // under a payment that may be about to land. The invoice's own validity bounds the wait (it ends as expired or failure), so this cannot hold a row for good.
        if (result.Status != "success")
        {
            _logger.LogInformation(
                "Monobank invoice {InvoiceId} reports {Status} for refused payment {PaymentId} (tenant {TenantId}): a retry may be in flight; the lapse is deferred a tick.",
                invoiceId.Value, result.Status, payment.Id, payment.TenantId.Value);
            return FailedPaymentCheck.Unknown;
        }

        _logger.LogWarning(
            "Monobank invoice {InvoiceId} reports success for payment {PaymentId} (tenant {TenantId}) that was refused at {FailedAt} with {FailureCode}: a retry on the same invoice was paid and its webhook never applied.",
            invoiceId.Value, payment.Id, payment.TenantId.Value, payment.FailedAt, payment.FailureCode);

        var previous = payment.Status;
        var outcome = MonobankInvoiceStatus.Apply(payment, result.Status, result.FailureCode, result.RawBody, now);
        // #10908 — FailureLapsedAt is still null here (the sweep asks BEFORE it lapses), so the success is an ordinary Completed.
        if (outcome is not (MonobankStatusOutcome.Completed or MonobankStatusOutcome.SettledAfterFailure))
            return FailedPaymentCheck.Unknown;

        FlagReportedAmount(outcome, payment, result.RawBody, invoiceId, now);

        return await CommitSettlementAsync(payment, previous, invoiceId, result, "lapse", now, cancellationToken).ConfigureAwait(false) is Requery.Settled
            ? FailedPaymentCheck.Superseded
            : FailedPaymentCheck.Unknown;
    }

    /// <returns>How many payments the provider's answer actually SETTLED (completed or failed).</returns>
    public async Task<int> HandleAsync(ReconcileMonobankInvoicesCommand command, CancellationToken cancellationToken)
    {
        var stuck = await _payments
            .GetStuckMonobankInvoicesAsync(
                command.Now - command.Grace, command.Now - command.MaxAge, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (stuck.Count == 0)
            return 0;

        var settled = 0;

        foreach (var payment in stuck)
        {
            // EVERY row is isolated, not only the credential refusal below. The batch is
            // OrderBy(CreatedAt).Take(N), so an unhandled throw does not merely lose this tick: the
            // offending row is still the HEAD of the batch on the next tick and on every tick after, so
            // one bad row blocks every younger row from ever being re-queried and the bug this handler
            // exists to fix comes back for everyone behind it. Paired with the per-row commit below, so a
            // row already settled earlier in the batch is not discarded along with the failure.
            try
            {
                if (await ReconcileOneAsync(payment, command.Now, "sweep", cancellationToken).ConfigureAwait(false) is Requery.Settled)
                    settled++;
            }
            catch (Exception ex)
            {
                // Includes a failed COMMIT, which leaves this row's transition sitting on the tracked
                // context — the next row's commit would carry it along. That is tolerable and is not
                // silently so: the transition is a legitimate settlement either way, and rethrowing
                // instead would poison the batch head, which is the failure this catch exists to prevent.
                _logger.LogError(
                    ex, "Monobank invoice reconciliation failed for payment {PaymentId}; left pending for the next sweep.",
                    payment.Id);
            }
        }

        return settled;
    }

    private async Task<(MonobankInvoiceId InvoiceId, ResolvedProviderCredential Credential)?> ResolveQueryAsync(
        Payment payment, string trigger, CancellationToken cancellationToken)
    {
        // The query guarantees this, but reading it off the row rather than asserting it keeps the
        // handler honest about what it is asking monobank BY.
        if (payment.MonobankInvoiceId is not { } invoiceId)
        {
            _logger.LogWarning(
                "Monobank re-query ({Trigger}) skipped for payment {PaymentId} (tenant {TenantId}): it carries no invoice id.",
                trigger, payment.Id, payment.TenantId.Value);
            return null;
        }

        // The tenant-scoped read is safe inside a cross-tenant sweep for the same reason it is in
        // ReconcileStuckRefundsHandler: the row carries its own TenantId and every read and write
        // below is scoped to THAT tenant.
        //
        // #4544 / DEC-094 rule 1 — the status must be asked of the very connection that MINTED the
        // invoice, which is the order's payee and under hoteling is the event's owner, not the venue.
        // A row whose order has vanished is skipped rather than queried against the venue as a guess:
        // the wrong merchant account answers "no such invoice", which is indistinguishable from an
        // invoice that genuinely failed.
        var order = await _orders.FindAsync(payment.OrderId, payment.TenantId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            _logger.LogWarning(
                "Monobank re-query ({Trigger}) skipped for invoice {InvoiceId}: payment {PaymentId} (tenant {TenantId}) names order {OrderId}, which was not found.",
                trigger, invoiceId.Value, payment.Id, payment.TenantId.Value, payment.OrderId);
            return null;
        }

        // A studio may legally disconnect its provider once nothing is blocking-pending, and this
        // sweep runs long after the checkout it is asking about — so the resolver refusing with
        // payment.provider_not_connected is an ordinary outcome here, not an error. Skipped, not
        // thrown: this is a batch, and throwing would abandon every remaining row behind one
        // disconnected studio. Such a row is bounded by this sweep's own MaxAge — it drops out of the
        // batch once it is older than that — rather than by another worker's TTL (#5073).
        ResolvedProviderCredential credential;
        try
        {
            credential = await _credentials
                .ResolveAsync(order.Payee, PaymentProvider.Monobank, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(
                ex, "Monobank invoice {InvoiceId} could not be re-queried ({Trigger}): the credential of payee {Payee} did not resolve (payment {PaymentId}, tenant {TenantId}).",
                invoiceId.Value, trigger, order.Payee, payment.Id, payment.TenantId.Value);
            return null;
        }

        return (invoiceId, credential);
    }

    private async Task<Requery> ReconcileOneAsync(Payment payment, DateTimeOffset now, string trigger, CancellationToken cancellationToken)
    {
        var query = await ResolveQueryAsync(payment, trigger, cancellationToken).ConfigureAwait(false);
        if (query is not var (invoiceId, credential))
            return Requery.Unanswered;

        var result = await _api
            .GetInvoiceStatusAsync(invoiceId.Value, credential.PlaintextCredential, cancellationToken)
            .ConfigureAwait(false);

        // INCONCLUSIVE, not failed. A status query that did not reach monobank says nothing about the
        // invoice, and settling a payment on it is the one answer that cannot be walked back. Leave
        // the row Pending — the next sweep asks again, and a status query can never charge.
        if (result is null)
        {
            _logger.LogInformation(
                "Monobank status query ({Trigger}) for invoice {InvoiceId} (payment {PaymentId}, tenant {TenantId}) was inconclusive: no usable answer from the provider; payment left {PaymentStatus}.",
                trigger, invoiceId.Value, payment.Id, payment.TenantId.Value, payment.Status);
            return Requery.Unanswered;
        }

        var previous = payment.Status;
        var outcome = MonobankInvoiceStatus.Apply(
            payment, result.Status, result.FailureCode, result.RawBody, now);

        switch (outcome)
        {
            // #5064 — this sweep is AUTHORITATIVE, not a presumption: `result` came from a REAL query
            // against monobank's own status endpoint, the same kind of fact a webhook callback carries.
            // A lost race here must therefore reload and reapply the SAME already-known result once
            // (CommitSettlementAsync), never just skip-and-log the way ExpireStalePaymentsHandler does —
            // skipping would let a local PRESUMPTION (e.g. the expiry worker's `Expired`) permanently
            // shadow a fact this sweep already confirmed with the provider. And "permanently" is not
            // hyperbole: GetStuckMonobankInvoicesAsync filters `Status == Pending`, so once this row is no
            // longer Pending it drops out of this sweep's own query and is never re-queried again — a
            // skipped conflict here would leave a genuinely-paid invoice reading Expired forever.
            case MonobankStatusOutcome.Completed:
            case MonobankStatusOutcome.Failed:
            case MonobankStatusOutcome.Expired:
            case MonobankStatusOutcome.SettledAfterFailure:
            case MonobankStatusOutcome.ReversedAfterSettlement:
                FlagReportedAmount(outcome, payment, result.RawBody, invoiceId, now);
                return await CommitSettlementAsync(payment, previous, invoiceId, result, trigger, now, cancellationToken).ConfigureAwait(false);

            case MonobankStatusOutcome.AcceptedByHand:
                return await RecordIfPaidTwiceAsync(payment, result, invoiceId, trigger, now, cancellationToken).ConfigureAwait(false);

            case MonobankStatusOutcome.ReversedInPart:
                _logger.LogWarning(
                    "Monobank invoice {InvoiceId} reports reversed ({Trigger}) but only a part of the charge went back; payment {PaymentId} (tenant {TenantId}) left as it is.",
                    invoiceId.Value, trigger, payment.Id, payment.TenantId.Value);
                return Requery.Unchanged;

            case MonobankStatusOutcome.AlreadySettled:
                // Another path settled this row between the batch read and now. Not an error, and not a
                // settlement THIS sweep made, so it is not counted.
                _logger.LogInformation(
                    "Monobank invoice {InvoiceId} reports {Status} ({Trigger}), but payment {PaymentId} (tenant {TenantId}) is already {PaymentStatus}; left as it is.",
                    invoiceId.Value, result.Status, trigger, payment.Id, payment.TenantId.Value, payment.Status);
                return Requery.Unchanged;

            case MonobankStatusOutcome.NonTerminal:
                // Past validity = 3600 and monobank still says in-flight. Not an error and not
                // actionable from here — the next sweep asks again, and this command's own MaxAge bounds
                // how long that continues (#5073; it named PaymentExpiryWorker's TTL until then, which is
                // exactly the cross-file owner this issue removed from the sibling comment above).
                _logger.LogInformation(
                    "Monobank invoice {InvoiceId} is still {Status} ({Trigger}, payment {PaymentId}, tenant {TenantId}); left pending.",
                    invoiceId.Value, result.Status, trigger, payment.Id, payment.TenantId.Value);
                return Requery.Unchanged;

            default:
                _logger.LogWarning(
                    "Monobank status query ({Trigger}) for invoice {InvoiceId} returned an unrecognised status {Status}; payment {PaymentId} (tenant {TenantId}) left unchanged.",
                    trigger, invoiceId.Value, result.Status, payment.Id, payment.TenantId.Value);
                return Requery.Unchanged;
        }
    }

    private async Task<Requery> RecordIfPaidTwiceAsync(
        Payment payment, MonobankInvoiceStatusResult result, MonobankInvoiceId invoiceId, string trigger, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (result.Status is not "success")
        {
            AcceptedByHandWarning.Log(_logger, payment, result.Status, invoiceId.Value);
            return Requery.Unchanged;
        }

        if (await PaidTwice.RecordAsync(_payments, payment, result.RawBody, now, _logger, cancellationToken).ConfigureAwait(false))
            return Requery.Unchanged;

        await AskAgainLaterAsync(payment, invoiceId, trigger, now, cancellationToken).ConfigureAwait(false);
        return Requery.Unrecorded;
    }

    // #12396 — the sweep reads Pending rows only, so a fact that lost every save on a row somebody else moved on would never be asked about again.
    // A replay already holds its own queued row, and keeps it.
    private async Task AskAgainLaterAsync(
        Payment payment, MonobankInvoiceId invoiceId, string trigger, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (trigger != ReplayTrigger)
            await _queuedCallbacks
                .TryAddAsync(QueuedMonobankCallback.StatusRecheck(payment.TenantId, invoiceId, payment.Id, now), cancellationToken)
                .ConfigureAwait(false);
    }

    // #10905 (audit B9) — the live callback and the replay flag a settlement whose reported amount differs from what the row was minted for
    // (MonobankCallbackApplier, #5889); the status sweep called MonobankInvoiceStatus.Apply directly and never did, so the same mismatch settled silently
    // when it was found by the sweep, the lapse check or a checkout resume. Only a settlement is judged: a refusal carries no amount worth comparing.
    private void FlagReportedAmount(MonobankStatusOutcome outcome, Payment payment, string rawBody, MonobankInvoiceId invoiceId, DateTimeOffset now)
    {
        if (outcome is MonobankStatusOutcome.Completed or MonobankStatusOutcome.SettledAfterFailure)
            ProviderReportedAmount.Flag(payment, MonobankCallbackPayload.ReadAmountKopecks(rawBody), now, _logger, invoiceId.Value);
    }

    private async Task<Requery> CommitSettlementAsync(
        Payment payment, PaymentStatus previous, MonobankInvoiceId invoiceId, MonobankInvoiceStatusResult result, string trigger,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        // COMMITTED PER ROW, not once at the end of the batch — narrows the gap between this row's READ
        // and its WRITE to one round trip, so a concurrent authoritative writer (a webhook, the host's
        // manual Accept) racing this exact row has as small a window as possible to land in.
        if (await _payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogInformation(
                "Monobank invoice {InvoiceId} re-queried by {Trigger}: provider says {Status} (errCode {ErrCode}); payment {PaymentId} (order {OrderId}, tenant {TenantId}) {PreviousStatus} -> {PaymentStatus}.",
                invoiceId.Value, trigger, result.Status, result.FailureCode, payment.Id, payment.OrderId, payment.TenantId.Value, previous, payment.Status);
            return Requery.Settled;
        }

        // Lost the race. Reload and reapply the SAME already-known provider result once — never re-query
        // monobank again, the fact we have is still true. MonobankInvoiceStatus.Apply reads the RELOADED
        // row's current status, so it self-corrects regardless of what `outcome` originally was (e.g. a
        // "success" result applied to a row the winner already marked Failed correctly falls into
        // SettledAfterFailure, not a blind overwrite).
        var reloaded = await _payments.FindByMonobankInvoiceIdAsync(invoiceId, cancellationToken).ConfigureAwait(false);
        if (reloaded is null)
        {
            _logger.LogWarning(
                "Monobank invoice {InvoiceId} ({Trigger}): payment {PaymentId} (tenant {TenantId}) was gone when the retry reloaded it; {Status} not applied.",
                invoiceId.Value, trigger, payment.Id, payment.TenantId.Value, result.Status);
            return Requery.Unchanged; // gone by the time we retried — nothing left to apply the result to.
        }

        var retryOutcome = MonobankInvoiceStatus.Apply(reloaded, result.Status, result.FailureCode, result.RawBody, now);
        FlagReportedAmount(retryOutcome, reloaded, result.RawBody, invoiceId, now);

        if (retryOutcome is MonobankStatusOutcome.AcceptedByHand)
        {
            // #12365 — the writer that won the race was the host's manual accept.
            return await RecordIfPaidTwiceAsync(reloaded, result, invoiceId, trigger, now, cancellationToken).ConfigureAwait(false);
        }

        if (retryOutcome is MonobankStatusOutcome.AlreadySettled)
        {
            _logger.LogInformation(
                "Monobank invoice {InvoiceId} reports {Status}, but payment {PaymentId} was already settled by another writer with the same or a later fact; left as it is.",
                invoiceId.Value, result.Status, reloaded.Id);
            return Requery.Unchanged;
        }

        if (!await _payments.TrySaveConcurrentlyAsync(reloaded, cancellationToken).ConfigureAwait(false))
        {
            // Bounded to one retry. A Pending row is asked about again by the sweep; money moved either way is also queued (#12396), because the
            // writer that won may have taken the row out of Pending.
            _logger.LogWarning(
                "Monobank invoice {InvoiceId} ({Trigger}, payment {PaymentId}, tenant {TenantId}) lost the concurrency race twice while being re-queried as {Status}; left for a later tick.",
                invoiceId.Value, trigger, payment.Id, payment.TenantId.Value, result.Status);
            if (result.Status is "success" or "reversed")
                await AskAgainLaterAsync(payment, invoiceId, trigger, now, cancellationToken).ConfigureAwait(false);
            return Requery.Unrecorded;
        }

        _logger.LogInformation(
            "Monobank invoice {InvoiceId} re-queried by {Trigger} (after one concurrency retry): provider says {Status}; payment {PaymentId} (tenant {TenantId}) now {PaymentStatus}.",
            invoiceId.Value, trigger, result.Status, reloaded.Id, reloaded.TenantId.Value, reloaded.Status);
        return Requery.Settled;
    }

    // #5887 — the replay sweep for QueuedMonobankCallback: same per-row isolation and per-row commit
    // shape as HandleAsync above, for the same reason (#5073) — one row whose payee never reconnects
    // must not block every younger queued row behind it.
    /// <returns>How many queued callbacks this call actually REPLAYED (verified and applied).</returns>
    public async Task<int> HandleReplayAsync(ReplayQueuedMonobankCallbacksCommand command, CancellationToken cancellationToken)
    {
        var pending = await _queuedCallbacks.GetPendingAsync(command.BatchSize, cancellationToken).ConfigureAwait(false);

        if (pending.Count == 0)
            return 0;

        var replayed = 0;

        foreach (var queued in pending)
        {
            try
            {
                replayed += await ReplayOneAsync(queued, command.Now, command.MaxAge, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex, "Queued Monobank callback replay failed for invoice {InvoiceId}; left pending for the next sweep.",
                    queued.MonobankInvoiceId.Value);
            }
        }

        return replayed;
    }

    /// <returns>1 when this call replayed the callback, 0 otherwise.</returns>
    private async Task<int> ReplayOneAsync(
        QueuedMonobankCallback queued, DateTimeOffset now, TimeSpan maxAge, CancellationToken cancellationToken)
    {
        if (now - queued.ReceivedAt > maxAge)
        {
            queued.MarkExpired(now);
            await _queuedCallbacks.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogWarning(
                "Queued Monobank callback {QueuedId} for invoice {InvoiceId} (payment {PaymentId}, tenant {TenantId}, received {ReceivedAt}) was never applied within its age bound; dropped.",
                queued.Id, queued.MonobankInvoiceId.Value, queued.PaymentId, queued.TenantId.Value, queued.ReceivedAt);
            return 0;
        }

        // Same lookups the live handler makes, in the same order: the payment names the order, and
        // the order names the payee whose credential must resolve before anything else can proceed.
        var payment = await _payments.FindByMonobankInvoiceIdAsync(queued.MonobankInvoiceId, cancellationToken).ConfigureAwait(false);
        if (payment is null)
        {
            queued.MarkExpired(now); // gone — nothing left to apply this callback to.
            await _queuedCallbacks.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogWarning(
                "Queued Monobank callback {QueuedId} for invoice {InvoiceId} (tenant {TenantId}) dropped: no payment carries this invoice any more.",
                queued.Id, queued.MonobankInvoiceId.Value, queued.TenantId.Value);
            return 0;
        }

        // #12396 — no stored body to verify: the question is put to monobank again, and the row waits until its answer is on the ledger.
        if (queued.IsStatusRecheck)
        {
            if (await ReconcileOneAsync(payment, now, ReplayTrigger, cancellationToken).ConfigureAwait(false) is Requery.Unanswered or Requery.Unrecorded)
                return 0;

            queued.MarkReplayed(now);
            await _queuedCallbacks.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return 1;
        }

        var order = await _orders.FindAsync(payment.OrderId, payment.TenantId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            queued.MarkExpired(now); // same reasoning as the live handler's own order-not-found branch: unverifiable, permanently.
            await _queuedCallbacks.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogWarning(
                "Queued Monobank callback {QueuedId} for invoice {InvoiceId} (payment {PaymentId}, tenant {TenantId}) dropped: its order {OrderId} was not found, so it can never be verified.",
                queued.Id, queued.MonobankInvoiceId.Value, payment.Id, payment.TenantId.Value, payment.OrderId);
            return 0;
        }

        ResolvedProviderCredential credential;
        try
        {
            credential = await _credentials.ResolveAsync(order.Payee, PaymentProvider.Monobank, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogInformation(
                "Queued Monobank callback {QueuedId} for invoice {InvoiceId} (payment {PaymentId}, tenant {TenantId}): the credential of payee {Payee} still does not resolve ({Code}); left pending.",
                queued.Id, queued.MonobankInvoiceId.Value, payment.Id, payment.TenantId.Value, order.Payee, ex.Message);
            return 0; // still unresolvable — try again next tick, until MaxAge above gives up on it.
        }

        string rawBody;
        try
        {
            rawBody = _encryption.Decrypt(queued.RawBodyCipherText, order.Payee);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // #10905 — logged with what identifies the entry, then rethrown: the outer sweep logs the failure and the entry stays Pending for the next
            // tick, exactly as before. A transient key or store error must not discard a genuine settlement, so nothing is marked failed here.
            _logger.LogError(
                ex, "Queued Monobank callback {QueuedId} for invoice {InvoiceId} (payment {PaymentId}, tenant {TenantId}) could not be decrypted; left pending for the next sweep.",
                queued.Id, queued.MonobankInvoiceId.Value, payment.Id, payment.TenantId.Value);
            throw;
        }

        // The queue defers verification, it never weakens it — same call, same arguments a live
        // delivery would have used. Only a payload that verifies against a NOW-resolvable credential
        // is ever applied.
        if (!await _signature.VerifySignatureAsync(rawBody, queued.XSignBase64, credential.PlaintextCredential, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogWarning(
                "Queued Monobank callback {QueuedId} for invoice {InvoiceId} (payment {PaymentId}, tenant {TenantId}) failed signature verification on replay; discarding as tampered or stale.",
                queued.Id, queued.MonobankInvoiceId.Value, payment.Id, payment.TenantId.Value);
            queued.MarkVerificationFailed(now);
            await _queuedCallbacks.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (!MonobankCallbackPayload.TryParse(rawBody, out var payload) || payload is null)
        {
            // A verified signature over an unparsable body should not happen — the signature covers
            // exactly the bytes that were parsed at capture time — but nothing here trusts that on
            // faith either. Treated the same as a failed verification: never applied.
            _logger.LogError(
                "Queued Monobank callback for invoice {InvoiceId} verified but its stored body could not be parsed; discarding.",
                queued.MonobankInvoiceId.Value);
            queued.MarkVerificationFailed(now);
            await _queuedCallbacks.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return 0;
        }

        var isWalletCreation = MonobankCallbackApplier.IsWalletCreation(payload.WalletStatus, payload.WalletCardToken);
        if (!payment.IsClientErased && MonobankCallbackApplier.ShouldStoreCard(payload.WalletStatus, payload.WalletCardToken, payload.Status))
        {
            var display = MonobankCallbackApplier.ParseMaskedPan(payload.WalletMaskedPan);
            await _saveStoredPaymentMethod.HandleAsync(
                new SaveStoredPaymentMethodCommand(
                    payment.TenantId, payment.ClientId, PaymentProvider.Monobank,
                    new ProviderToken(payload.WalletCardToken!), display),
                cancellationToken).ConfigureAwait(false);
        }

        var hasPaymentStatus = !string.IsNullOrEmpty(payload.Status);

        // #5887 review — mirrors the live handler's own #2371 guard: a verified body that carries
        // neither a status nor a wallet-created event is unexpected (a malformed payload, or a
        // garbled field), not a legitimate no-op. The row still resolves as Replayed below — there is
        // nothing further replay can do with an empty fact — but silently doing so would hide exactly
        // the trace #2371 exists to keep.
        if (!hasPaymentStatus && !isWalletCreation)
            _logger.LogWarning(
                "Queued Monobank callback for invoice {InvoiceId} carried neither a payment status nor a wallet-created event on replay (WalletStatus={WalletStatus}); payment left unchanged.",
                queued.MonobankInvoiceId.Value, payload.WalletStatus);

        _logger.LogInformation(
            "Replaying queued Monobank callback {QueuedId} for invoice {InvoiceId}: status {Status}, errCode {ErrCode}, payment {PaymentId} (order {OrderId}, tenant {TenantId}) is {PaymentStatus}, queued {QueuedAt}.",
            queued.Id, queued.MonobankInvoiceId.Value, payload.Status, payload.FailureCode, payment.Id, payment.OrderId, payment.TenantId.Value, payment.Status, queued.ReceivedAt);

        var outcome = MonobankCallbackApplier.ApplyPaymentStatus(payment, payload.Status, payload.FailureCode, rawBody, hasPaymentStatus, now, _logger, queued.MonobankInvoiceId.Value);
        var applied = payment;

        var committed = await _payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false);
        if (!committed)
        {
            var reloaded = await _payments.FindByMonobankInvoiceIdAsync(queued.MonobankInvoiceId, cancellationToken).ConfigureAwait(false);
            if (reloaded is null)
            {
                // Gone by the time we retried — nothing left to ever apply this callback to. Distinct
                // from the live handler's equivalent branch (which simply returns 200 and lets
                // monobank's own redelivery or the status sweep try again): this callback IS the
                // recovery mechanism, so there is no "again" once its target has vanished.
                queued.MarkExpired(now);
                await _queuedCallbacks.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                _logger.LogWarning(
                    "Queued Monobank callback {QueuedId} for invoice {InvoiceId} (tenant {TenantId}) dropped: the payment was gone when the retry reloaded it.",
                    queued.Id, queued.MonobankInvoiceId.Value, queued.TenantId.Value);
                return 0;
            }

            outcome = MonobankCallbackApplier.ApplyPaymentStatus(reloaded, payload.Status, payload.FailureCode, rawBody, hasPaymentStatus, now, _logger, queued.MonobankInvoiceId.Value);
            applied = reloaded;
            committed = await _payments.TrySaveConcurrentlyAsync(reloaded, cancellationToken).ConfigureAwait(false);

            if (!committed)
            {
                // #5887 review — bounded to one retry like the live handler, but the CONSEQUENCE
                // differs: the live handler's equivalent loss is harmless (monobank's own redelivery
                // or the status sweep is still coming). Here the queued row is the only place this
                // fact is held, so it must stay Pending rather than being marked Replayed — a false
                // "replayed successfully" would permanently discard a write that never actually
                // landed, with no further sweep tick ever revisiting it (RequirePending forbids any
                // transition once a row leaves Pending, and GetPendingAsync excludes it thereafter).
                _logger.LogWarning(
                    "Queued Monobank callback for invoice {InvoiceId} lost the concurrency race twice during replay; left pending for the next sweep tick.",
                    queued.MonobankInvoiceId.Value);
                return 0;
            }
        }

        // #12365 — the queued body is the only copy of this `success`: it stays pending until the second sum is on the ledger.
        if (outcome is MonobankStatusOutcome.AcceptedByHand && payload.Status is "success"
            && !await PaidTwice.RecordAsync(_payments, applied, rawBody, now, _logger, cancellationToken).ConfigureAwait(false))
            return 0;

        queued.MarkReplayed(now);
        await _queuedCallbacks.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogInformation(
            "Queued Monobank callback for invoice {InvoiceId} replayed successfully.",
            queued.MonobankInvoiceId.Value);
        return 1;
    }
}
