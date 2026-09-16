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

public sealed class ReconcileMonobankInvoicesHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IMonobankApiClient _api;
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly ILogger<ReconcileMonobankInvoicesHandler> _logger;

    public ReconcileMonobankInvoicesHandler(
        IPaymentRepository payments, IOrderRepository orders, IMonobankApiClient api,
        IPaymentProviderCredentialResolver credentials, ILogger<ReconcileMonobankInvoicesHandler> logger)
    {
        _payments = payments;
        _orders = orders;
        _api = api;
        _credentials = credentials;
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

        await ReconcileOneAsync(attempt, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);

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

        await ReconcileOneAsync(attempt, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);

        var refreshed = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        return refreshed.LastOrDefault(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, orderId));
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
                settled += await ReconcileOneAsync(payment, command.Now, cancellationToken).ConfigureAwait(false);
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

    /// <returns>1 when the provider's answer settled the payment, 0 otherwise.</returns>
    private async Task<int> ReconcileOneAsync(Payment payment, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The query guarantees this, but reading it off the row rather than asserting it keeps the
        // handler honest about what it is asking monobank BY.
        if (payment.MonobankInvoiceId is not { } invoiceId)
            return 0;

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
            return 0;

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
                ex, "Monobank invoice {InvoiceId} could not be re-queried: the payee's credential did not resolve.",
                invoiceId.Value);
            return 0;
        }

        var result = await _api
            .GetInvoiceStatusAsync(invoiceId.Value, credential.PlaintextCredential, cancellationToken)
            .ConfigureAwait(false);

        // INCONCLUSIVE, not failed. A status query that did not reach monobank says nothing about the
        // invoice, and settling a payment on it is the one answer that cannot be walked back. Leave
        // the row Pending — the next sweep asks again, and a status query can never charge.
        if (result is null)
            return 0;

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
                return await CommitSettlementAsync(payment, invoiceId, result, now, cancellationToken).ConfigureAwait(false);

            case MonobankStatusOutcome.AlreadySettled:
                // Another path settled this row between the batch read and now. Not an error, and not a
                // settlement THIS sweep made, so it is not counted.
                _logger.LogInformation(
                    "Monobank invoice {InvoiceId} reports expired, but the payment was already settled; left as it is.",
                    invoiceId.Value);
                return 0;

            case MonobankStatusOutcome.NonTerminal:
                // Past validity = 3600 and monobank still says in-flight. Not an error and not
                // actionable from here — the next sweep asks again, and this command's own MaxAge bounds
                // how long that continues (#5073; it named PaymentExpiryWorker's TTL until then, which is
                // exactly the cross-file owner this issue removed from the sibling comment above).
                _logger.LogInformation(
                    "Monobank invoice {InvoiceId} is still {Status} past its validity window; left pending.",
                    invoiceId.Value, result.Status);
                return 0;

            default:
                _logger.LogWarning(
                    "Monobank status query for invoice {InvoiceId} returned an unrecognised status {Status}; payment left unchanged.",
                    invoiceId.Value, result.Status);
                return 0;
        }
    }

    /// <returns>1 when this call committed the settlement, 0 otherwise (already settled by another writer, or lost the race twice).</returns>
    private async Task<int> CommitSettlementAsync(
        Payment payment, MonobankInvoiceId invoiceId, MonobankInvoiceStatusResult result, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // COMMITTED PER ROW, not once at the end of the batch — narrows the gap between this row's READ
        // and its WRITE to one round trip, so a concurrent authoritative writer (a webhook, the host's
        // manual Accept) racing this exact row has as small a window as possible to land in.
        if (await _payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogInformation(
                "Monobank invoice {InvoiceId} was re-queried past its validity window and settled as {Status}.",
                invoiceId.Value, result.Status);
            return 1;
        }

        // Lost the race. Reload and reapply the SAME already-known provider result once — never re-query
        // monobank again, the fact we have is still true. MonobankInvoiceStatus.Apply reads the RELOADED
        // row's current status, so it self-corrects regardless of what `outcome` originally was (e.g. a
        // "success" result applied to a row the winner already marked Failed correctly falls into
        // SettledAfterFailure, not a blind overwrite).
        var reloaded = await _payments.FindByMonobankInvoiceIdAsync(invoiceId, cancellationToken).ConfigureAwait(false);
        if (reloaded is null)
            return 0; // gone by the time we retried — nothing left to apply the result to.

        var retryOutcome = MonobankInvoiceStatus.Apply(reloaded, result.Status, result.FailureCode, result.RawBody, now);

        if (retryOutcome is MonobankStatusOutcome.AlreadySettled)
        {
            _logger.LogInformation(
                "Monobank invoice {InvoiceId} reports {Status}, but payment {PaymentId} was already settled by another writer with the same or a later fact; left as it is.",
                invoiceId.Value, result.Status, reloaded.Id);
            return 0;
        }

        if (!await _payments.TrySaveConcurrentlyAsync(reloaded, cancellationToken).ConfigureAwait(false))
        {
            // Bounded to one retry. A third writer squeezing into this exact window is left to the NEXT
            // sweep tick — this row is still Pending-or-whatever-the-second-winner-left-it, and the sweep
            // itself is the retry mechanism at that point.
            _logger.LogWarning(
                "Monobank invoice {InvoiceId} lost the concurrency race twice while being re-queried as {Status}; left for the next sweep tick.",
                invoiceId.Value, result.Status);
            return 0;
        }

        _logger.LogInformation(
            "Monobank invoice {InvoiceId} was re-queried past its validity window and settled as {Status} (after one concurrency retry).",
            invoiceId.Value, result.Status);
        return 1;
    }
}
