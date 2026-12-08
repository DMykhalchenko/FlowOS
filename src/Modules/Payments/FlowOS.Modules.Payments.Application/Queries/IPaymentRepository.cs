// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public interface IPaymentRepository
{
    Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken cancellationToken);

    // #12069 — the order a payment belongs to, read WITHOUT tracking the row: a handler that must take the order's lock (IOrderRepository.LockOrderAsync)
    // learns which order to lock here, and its first tracked read of the payment then comes after the lock. A row tracked before the lock is not
    // refreshed by a later read in the same scope, so a decision made on it would be made on what the row was before the lock was granted.
    // The default reads through FindAsync, which is what an in-memory fake has.
    async Task<OrderId?> FindOrderIdAsync(PaymentId id, TenantId tenantId, CancellationToken cancellationToken)
        => (await FindAsync(id, tenantId, cancellationToken).ConfigureAwait(false))?.OrderId;
    // ADR-0017 — the provider's own matching key, unique per tenant: a callback names this string and must
    // resolve exactly one settlement row. NOT the way to find "the payment for booking X" — that goes
    // through IOrderRepository.FindBySubjectRefAsync and then GetByOrderAsync, because an order may carry
    // several settlements and several subjects over its life.
    Task<Payment?> FindByProviderOrderRefAsync(TenantId tenantId, string providerOrderRef, CancellationToken cancellationToken);

    // Every settlement row against one order — the ledger the balance is derived from.
    Task<IReadOnlyList<Payment>> GetByOrderAsync(OrderId orderId, TenantId tenantId, CancellationToken cancellationToken);
    Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken cancellationToken);

    // A time WINDOW rather than a page (#2479): the «Оплати» feed cell shows a span of time — pending
    // above «зараз», settled history below — and narrows it by date, instead of paging an unbounded
    // table. Every status; the caller decides what each one means. A row in RefundOwed is returned whatever its age (#11757), here and in the payee's analog below.
    Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken cancellationToken);

    // INV-PAY-012 guards (Disconnect/Rotate) key on this, not CountByTenantAsync: a Pending payment only
    // depends on the credential of the provider IT used — a pending charge under provider A has no bearing
    // on rotating or disconnecting provider B's credential.
    Task<int> CountByTenantAndProviderAsync(TenantId tenantId, PaymentProvider provider, PaymentStatus? status, CancellationToken cancellationToken);

    // #4544 — the same INV-PAY-012 question asked of a PAYEE rather than a tenant, which is the only form
    // of it that survives hoteling. A Payment is tenant-owned, so counting by tenant could only ever
    // protect a studio's rail; a practitioner's connection was left unguarded and #4545 pinned that as a
    // known hole, correct only while nothing routed money to one. This routes money to one.
    //
    // It is also STRICTLY MORE PRECISE for a studio: a payment in flight for a practitioner-owned class
    // happening in that studio depends on the practitioner's credential, not the venue's, so counting it
    // against the venue would block a rotation that is perfectly safe.
    //
    // #4601 — and it counts only the rows that could ACTUALLY be carrying money on this credential.
    // `credentialProven` is the connection's LastVerifiedAt: the provider has demonstrably accepted this
    // credential at least once (a callback whose signature validated, an API call it took). While it has
    // NOT, the only Pending rows that can be in flight are the ones the provider itself acknowledged —
    // a Monobank invoice it minted, a POS operation token it issued — plus every `SettlementKind.Refund`
    // row, which carries neither marker and is nonetheless a provider call already made (DEC-069-A).
    // THE IMPLEMENTATION IS THOSE THREE, and a fake that reproduces only the two markers answers 0 where
    // production answers 1, silently disarming this guard in every test that uses it.
    //
    // The one case that premise did NOT cover was closed at its source in #4605, not here: a Monobank
    // invoice whose response was lost used to leave a Pending row with no invoice id, because
    // CreateMonobankInvoiceHandler wrote the row, then called the API, then stamped both. It now mints
    // the invoice FIRST, so a lost response — or a token monobank refuses — leaves no row at all, and
    // every Monobank row that exists on an unproven credential carries the invoice id this count reads.
    // Widening the count back to every Pending row was rejected in both issues: it is what held the
    // credential lock shut on the rows below. A LiqPay row carries no such marker
    // by construction: it is written when the checkout form is generated, before LiqPay sees anything, so
    // a key LiqPay rejects at the door strands a Pending row that never carried a hryvnia — and, counted
    // as in-flight, held the credential lock for the full 24h expiry TTL, exactly when the broken
    // credential was the thing the host was trying to fix.
    Task<int> CountBlockingPendingForPayeeAsync(
        ConnectionOwner payee, PaymentProvider provider, bool credentialProven, CancellationToken cancellationToken);

    // #3417 — every tenant's stale Pending rows, for the expiry sweep. Cross-tenant BY DESIGN and the only
    // write path here that is: the sweep is a platform job with no tenant in context, the same shape as
    // FindByMonobankInvoiceIdAsync (a callback arrives naming an invoice, not a tenant). Every row it
    // returns still carries its own TenantId, and Payment.Expire touches nothing but that row's own state,
    // so no data crosses a tenant boundary — only the QUERY does.
    Task<IReadOnlyList<Payment>> GetStalePendingAsync(DateTimeOffset createdBefore, int take, CancellationToken cancellationToken);

    // #5808 — PaymentReminderSweeper's own candidate set, and deliberately NOT GetStalePendingAsync: that
    // query is `Status == Pending` only, and TWO independent workers can flip a row to Expired before the
    // sweep ever sees it — MonobankInvoiceReconciliationWorker on its own 15-minute tick once a Monobank
    // row is >70 minutes old (Grace), often BEFORE the reminder sweep's 60-minute AbandonedDelay has even
    // fired; and ExpireStalePaymentsCommand's provider-agnostic 24h Ttl, which is the ONLY thing that ever
    // reaps a LiqPay row (after asking LiqPay's status, #12366). Either way, once that happens,
    // `Status == Pending` excludes the row from GetStalePendingAsync forever, so the sweep never sees it
    // again and the client never hears anything — including the FINAL reminder, which is the one #5723 was
    // fixing for Monobank specifically. A locally-Expired row IS "abandoned" — nobody paid — so it must
    // stay a candidate regardless of which worker settled it.
    //
    // `expiredNotBefore` bounds the Expired half only, the same shape as GetStuckMonobankInvoicesAsync's
    // window (#5073): CreatedAt already self-limits the Pending half (a row leaves Pending within
    // ExpireStalePaymentsCommand's 24h Ttl), but Expired is a TERMINAL local status nothing ever moves the
    // row out of, so with no floor every invoice ever expired would be a candidate forever,
    // ordered oldest-first — starving the batch with history instead of the rows actually still due a
    // reminder. There is no compiled "how far ahead can a class be booked" constant to size this floor
    // against, so it is a deliberately generous, undocumented-elsewhere bound rather than a derived one:
    // wide enough to cover any FinalReminderLeadTime (12h before the class starts) for a booking made well
    // in advance, not a claim that no booking is ever older than that.
    Task<IReadOnlyList<Payment>> GetReminderCandidatesAsync(
        DateTimeOffset createdBefore, DateTimeOffset expiredNotBefore, int take, CancellationToken cancellationToken);

    // DEC-069-A (#3419) ruling #6 — every tenant's Refund-kind attempt rows still Pending past the grace
    // window, for RefundReconciliationWorker's status-check sweep. Cross-tenant like GetStalePendingAsync
    // and for the same reason: the sweep is a platform job with no tenant in context.
    Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(DateTimeOffset createdBefore, int take, CancellationToken cancellationToken);
    // #10937 layer 7 — the refund attempt of this charge that the provider could not confirm and that waits for the host's decision, or null.
    Task<Payment?> FindUnconfirmedRefundOfAsync(TenantId tenantId, PaymentId originalId, CancellationToken cancellationToken);
    // #3832 / owner ruling on #3845 — every tenant's REFUSED rows whose grace window has run out and which
    // have not been lapsed yet, for the abandonment sweep. Cross-tenant for the same reason as the two
    // above: the sweep is a platform job with no tenant in context, and LapseAfterFailure touches nothing
    // but the row's own state.
    //
    // Keyed on FailedAt, not CreatedAt: the grace the ruling describes starts when the card was REFUSED,
    // and a checkout the client sat on for an hour before being declined has not thereby used its grace up.
    Task<IReadOnlyList<Payment>> GetLapsedFailuresAsync(DateTimeOffset failedBefore, int take, CancellationToken cancellationToken);

    // #10901 — every tenant's payments that are RefundOwed, oldest first, for the backfill that makes sure each has the studio's «refund owed»
    // action item. Cross-tenant like the sweeps above: a platform job with no tenant in context, reading the row's own state only. Paged by
    // skip/take over a stable order (RefundOwedAt, then id), so a tick walks the whole set in batches instead of reading it at once.
    Task<IReadOnlyList<Payment>> GetRefundOwedAsync(int skip, int take, CancellationToken cancellationToken);

    // #5053 — every tenant's Pending monobank CHARGES whose invoice has outlived the provider's own
    // validity window, for MonobankInvoiceReconciliationWorker's status re-query. Cross-tenant for the
    // same reason as the three sweeps above: the sweep is a platform job with no tenant in context, and
    // each row is asked about, and transitioned, against its own tenant only.
    //
    // Narrower than GetStalePendingAsync. `Provider == Monobank` and a non-null invoice id, because the
    // status endpoint is asked BY invoice id — a row without one names nothing to query. That second
    // clause is also what keeps a Refund-kind row out today, which is the case that would actually hurt:
    // a refund attempt is swept by GetStuckRefundsAsync against the REFUND status endpoint, and asking
    // the INVOICE endpoint about one returns the original charge's status — a `success` that would settle
    // the refund row as a completed charge. CreateRefundAttempt stamps no invoice id, so the filter above
    // already excludes it.
    //
    // `Kind == Charge` is therefore REDUNDANT as the code stands, and is kept deliberately rather than
    // trimmed: it states the intent directly instead of leaving it to a property of a factory in another
    // file, so a later refund path that did stamp an invoice id cannot quietly walk into the trap above.
    // Said out loud because a mutation test proved the point — dropping this clause kills no test, and a
    // comment claiming it is the guard would have read as evidence that it is.
    //
    // A WINDOW, not just a floor (#5073). `createdNotBefore` is the older edge, and it exists because the
    // batch is OrderBy(CreatedAt).Take(N): a row that fails on every tick — a permanently-revoked
    // credential, say — stays at the HEAD of that ordering and occupies a slot on every tick after,
    // ahead of every younger row. What used to end that was PaymentExpiryWorker's Ttl reaping the row out
    // of Pending, which is a constant in a different worker in a different file that nothing here points
    // at; this bound belongs to the caller that owns this sweep.
    Task<IReadOnlyList<Payment>> GetStuckMonobankInvoicesAsync(
        DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken cancellationToken);

    // #6409 — every tenant's Pending monobank Tap-to-Phone charges inside the sweep's window, oldest first, for
    // TerminalChargeReconciliationWorker. Cross-tenant for the same reason as the sweeps above; each row is then
    // asked about with its OWN tenant's token (ConfirmTerminalChargeHandler). A row with no operation handle was
    // never handed to the terminal app, so there is nothing to ask monobank about. Same window shape (#5073).
    Task<IReadOnlyList<Payment>> GetStuckTerminalChargesAsync(
        DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken cancellationToken);

    // #6425 — the Refund-kind sibling of GetStuckTerminalChargesAsync, for TerminalRefundReconciliationWorker. A
    // separate method, not a Kind parameter on the charge query, because the two sweeps have independent windows
    // and callers (a lost refund callback and a lost charge callback are unrelated events at unrelated times).
    Task<IReadOnlyList<Payment>> GetStuckTerminalRefundsAsync(
        DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken cancellationToken);

    // #6093, DEC-137 §4/§6 — every settlement row this PLATFORM ACTOR is billed under, across every
    // tenant they have ever paid in. Platform-wide like the sweeps above, for the same reason: an
    // operator account merge has no tenant in context, and PlatformActorId is tenant-less (DEC-011 (only its InstructorAssignment part is DEC-031's)).
    Task<IReadOnlyList<Payment>> GetByClientAsync(PaymentClientId clientId, CancellationToken cancellationToken);

    // #6293 — the payee's analog of GetByTenantInWindowAsync, for the Teacher facet's «Оплати» cell.
    // A Payment row carries no Payee of its own (only its order does), so this is a JOIN against
    // orders — the same shape CountBlockingPendingForPayeeAsync already uses to ask a payee-scoped
    // question of a table that only carries a tenant.
    Task<IReadOnlyList<Payment>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #11061 — every settlement row a PERSON is billed under, with who is paid for each: the rows of the person's CRM clients (one per space they belong to) and the rows billed to the person
    // themselves (a payment to a teacher with no space). A CrmClient id and a PlatformActor id are both Guids, so the kind is part of the match. Cross-tenant by construction, like
    // GetByClientAsync, and for the same reason: the person belongs to no single space. A default member, so the many test doubles of this interface need no change.
    Task<IReadOnlyList<PersonSettlement>> GetByPersonAsync(Guid personActorId, IReadOnlyCollection<Guid> crmClientIds, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    // #7463 (DEC-269, D25-T3) — the same sum for a PAYEE: only what comes to that person, whatever studio took it. Default member, like the tenant one below.
    // #7462 (DEC-268, D25-O3) — «надійшло» of a space: the money that reached this studio in [from, to), summed in the database. A default member, so the many test doubles of
    // this interface need no change; PaymentRepository overrides it with the real sum.
    Task<long> SumReceivedByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    Task<long> SumReceivedByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    // D52-X66 / DEC-433 (#12216) — how many online payments this PAYEE took in [from, to): a charge on an online rail (monobank checkout, LiqPay) that reached
    // Completed in the window, by CompletedAt. A refund does not give the place back, so a charge refunded later still counts; terminal and cash rows never do.
    // A default member, like the sums above, so the many test doubles of this interface need no change.
    Task<int> CountOnlineTakenByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    Task AddAsync(Payment payment, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Commit <paramref name="payment"/>; <c>false</c> when it lost the race for its order id (#4612).</summary>
    /// <remarks>
    /// <para><b>The existence check in front of an insert is a READ, and nothing serialises two callers
    /// between it and the write.</b> Both pass it, both reach the insert, and the loser trips
    /// <c>uq_payments_tenant_order_id</c>. The Application layer cannot catch that: naming
    /// <c>PostgresErrorCodes.UniqueViolation</c> needs Npgsql, which this layer does not reference and
    /// should not. So the translation lives behind this interface, and the caller sees a bool it can turn
    /// into <c>payment.order_id_exists</c> — the same answer the sequential case gives — instead of a
    /// <c>DbUpdateException</c> escaping as a 500 with a stack trace.</para>
    ///
    /// <para><b>Why the save and not the add</b>, where <c>StoredPaymentMethodRepository.TryAddAsync</c>
    /// is the module's other precedent for the same catch. That one owns its whole transaction — one
    /// entity, one commit. The Monobank path does not: it writes the payment AND stamps
    /// <c>LastVerifiedAt</c> on the connection whose token the provider just accepted, deliberately in one
    /// transaction. A try-on-add would commit the payment by itself and leave the stamp to a second
    /// commit, splitting a property the handler states out loud. Answering at the save keeps both in one
    /// transaction and still puts the catch where Npgsql is.</para>
    ///
    /// <para><b>Only that one index answers <c>false</c>.</b> This transaction carries more than the
    /// payment, so a blanket "any unique violation" would report <c>order_id_exists</c> for a collision
    /// that had nothing to do with the order id — a wrong answer that reads like a handled one. Every
    /// other failure still throws.</para>
    ///
    /// <para><b>The payment is passed in so the refusal can detach exactly it</b> — an entry left
    /// <c>Added</c> would be retried by whatever commits on this scope next and fail again for the same
    /// reason. Detaching every Added payment instead would be a guess: the context is scoped, and one
    /// scope can hold another caller's pending work.</para>
    ///
    /// <para><b>A <c>false</c> means the caller must ABANDON THIS SCOPE, not carry on with it.</b> That is
    /// a real contract, not a caution, and it is stated because the tidier-sounding promise — "a losing
    /// attempt leaves nothing behind" — cannot be kept from here. Two reasons, both measured rather than
    /// supposed:</para>
    ///
    /// <para>The outbox interceptor drains during <c>SaveChanges</c>, and its drain calls
    /// <c>ClearDomainEvents()</c> on EVERY tracked carrier before the insert fails — not only on the
    /// payment. So by the time this catch runs, an event raised by some other aggregate in the same
    /// transaction (on this path, the connection's <c>PaymentProviderVerified</c>) has already been moved
    /// out of its aggregate and into an outbox row. Dropping that row loses the event outright; keeping it
    /// would publish an event for a payment that does not exist. Neither is a state to keep working in.</para>
    ///
    /// <para>And the payment is not the only thing this transaction may have added. A first-ever checkout
    /// for a subject ref also has an <c>Order</c> tracked as <c>Added</c> (<c>OrderProvisioner</c>
    /// deliberately does not commit), and <c>orders</c> carries no unique index on that ref — so a later
    /// commit on this same context would insert a SECOND order for one booking with nothing to refuse it.
    /// The detaching below is defence against the likeliest slip, not a guarantee of a clean context.</para>
    /// </remarks>
    Task<bool> TrySaveChangesAsync(Payment payment, CancellationToken cancellationToken);

    /// <summary>
    /// Commits <paramref name="payment"/>'s pending changes; <c>false</c> when a concurrent authoritative
    /// write already changed this row underneath us (xmin mismatch, #5064) — <paramref name="payment"/> is
    /// then DETACHED, so a fresh <c>FindAsync</c>/<c>FindByXAsync</c> on the same repository returns the
    /// row's true current state rather than the identity map's stale tracked copy.
    /// </summary>
    /// <remarks>
    /// <para><b>Unlike <see cref="TrySaveChangesAsync"/>, a <c>false</c> here does NOT require abandoning
    /// the scope.</b> That method's contract exists because an INSERT race can leave a SIBLING aggregate's
    /// event stranded in the outbox (the connection's own event, in that method's own case) — this method
    /// is for an UPDATE race on <c>Payment</c> alone, where only the payment itself (and any outbox row its
    /// OWN events produced this attempt) needs detaching. A caller processing a BATCH of distinct payments
    /// in one scope (the expiry sweep, the reconcile sweep) can safely continue to the next row. This holds
    /// only because none of this method's current callers mutate a SIBLING aggregate in the same unsaved
    /// unit of work as the conflicting payment — a future caller that does must mirror
    /// <see cref="TrySaveChangesAsync"/>'s scope-abandon contract instead, not assume this one's.</para>
    ///
    /// <para><b>What a caller does with <c>false</c> differs by role, not by this method</b> — a
    /// presumption-checking sweep (expiry worker, reconcile sweep) simply skips the row and lets its next
    /// tick re-query; a webhook (the authoritative source) reloads the row fresh and re-applies its SAME
    /// transition, because <c>Payment.IsSettleable</c> already accepts a re-application against whatever
    /// the winner left behind (<c>Pending</c> or <c>Expired</c>) — the transition itself was never wrong,
    /// only its target row went stale underneath it. The host's manual Accept surfaces the conflict instead
    /// of silently replaying a human's explicit assertion against state they have not seen.</para>
    /// </remarks>
    Task<bool> TrySaveConcurrentlyAsync(Payment payment, CancellationToken cancellationToken);

    /// <summary>
    /// Same contract as <see cref="TrySaveConcurrentlyAsync(Payment, CancellationToken)"/>, for a caller
    /// that mutates MORE THAN ONE <c>Payment</c> row in a single unit of work (<c>SettleRefundHandler</c>
    /// updates the refund attempt AND, sometimes, the original charge it reverses). A conflict on EITHER
    /// row rolls back and detaches BOTH — EF's <c>DbUpdateConcurrencyException</c> does not cheaply say
    /// which entry lost, and a caller that only detached the row it happened to pass to the single-payment
    /// overload would leave the other one dirty for whatever commits on this scope next.
    /// </summary>
    Task<bool> TrySaveConcurrentlyAsync(IReadOnlyCollection<Payment> payments, CancellationToken cancellationToken);

    /// <summary>
    /// #12366 — drops everything tracked but not saved. For a sweep that goes on after a row's transition threw half way: without it the next row's
    /// commit would carry the half-applied one. Only safe where each row commits its own work.
    /// </summary>
    void DiscardUnsaved();
}
