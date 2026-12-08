// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class PaymentRepository : IPaymentRepository
{
    private readonly PaymentsDbContext _db;
    public PaymentRepository(PaymentsDbContext db) => _db = db;

    public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Payments.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, cancellationToken);

    public async Task<OrderId?> FindOrderIdAsync(PaymentId id, TenantId tenantId, CancellationToken cancellationToken)
    {
        var row = await _db.Payments.AsNoTracking()
            .Where(p => p.Id == id && p.TenantId == tenantId)
            .Select(p => new { p.OrderId })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return row?.OrderId;
    }

    public Task<Payment?> FindByProviderOrderRefAsync(TenantId tenantId, string providerOrderRef, CancellationToken cancellationToken)
        => _db.Payments.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.ProviderOrderRef == providerOrderRef, cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetByOrderAsync(OrderId orderId, TenantId tenantId, CancellationToken cancellationToken)
        => await _db.Payments
            .Where(p => p.TenantId == tenantId && p.OrderId == orderId)
            .OrderBy(p => p.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken cancellationToken)
        => _db.Payments.FirstOrDefaultAsync(p => p.MonobankInvoiceId == invoiceId, cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken cancellationToken)
    {
        var query = _db.Payments.Where(p => p.TenantId == tenantId);
        if (status.HasValue) query = query.Where(p => p.Status == status.Value);
        return await query.OrderBy(p => p.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);
    }

    // The window is over CreatedAt — when the payment entered the operator's world. A settled payment's
    // own outcome time (AcceptedAt/FailedAt/RefundedAt) can fall outside the window its creation sits in,
    // and the feed's axis is «when did this reach me», not «when did it finish».
    //
    // #11757 — money still owed back (RefundOwed) is listed whatever its age: it is a thing to do, not history, and
    // an expired gift's charge is half a year old by the time it is owed.
    //
    // INV-PAY-040 (#9066) — only the payments of orders THIS studio is the payee of. A hoteling practitioner's
    // order carries the venue's TenantId but is the practitioner's money, which the venue cannot act on, so
    // listing it would offer keys the handlers refuse; the practitioner reads it through the payee-keyed
    // window instead.
    public async Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await (from payment in _db.Payments
                  join order in _db.Orders on payment.OrderId equals order.Id
                  where payment.TenantId == tenantId
                     && ((payment.CreatedAt >= @from && payment.CreatedAt <= to) || payment.Status == PaymentStatus.RefundOwed)
                     && order.Payee.Kind == ConnectionOwnerKind.Studio
                     && order.Payee.Id == tenantId.Value
                  orderby payment.CreatedAt descending, payment.Id // #11449 — the id keeps two payments of one instant in one order
                  select payment)
            .ToListAsync(cancellationToken);

    // Money that moved and stayed: a Charge or Cash row that is Completed (online, POS) or Accepted (recorded by the host), counted at the moment it settled — not when the
    // checkout was opened. A Comp, WriteOff or CreditOwed row moves none, a Refund row is the money going back, and a payment later refunded is no longer in these two statuses.
    public async Task<long> SumReceivedByTenantInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await (from payment in _db.Payments
                  join order in _db.Orders on payment.OrderId equals order.Id
                  where payment.TenantId == tenantId
                     && order.Payee.Kind == ConnectionOwnerKind.Studio
                     && order.Payee.Id == tenantId.Value
                     && (payment.Kind == SettlementKind.Charge || payment.Kind == SettlementKind.Cash)
                     && ((payment.Status == PaymentStatus.Completed && payment.CompletedAt >= @from && payment.CompletedAt < to)
                      || (payment.Status == PaymentStatus.Accepted && payment.AcceptedAt >= @from && payment.AcceptedAt < to))
                  select (long?)payment.AmountKopecks)
            .SumAsync(cancellationToken) ?? 0;

    // The payee's twin of the sum above (#7463): the order names who the money is for, so a teacher's income is the orders paid TO them, in any studio's books, and never a studio's own.
    public async Task<long> SumReceivedByPayeeInWindowAsync(
        ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await (from payment in _db.Payments
                  join order in _db.Orders on payment.OrderId equals order.Id
                  where order.Payee.Kind == payee.Kind && order.Payee.Id == payee.Id
                     && (payment.Kind == SettlementKind.Charge || payment.Kind == SettlementKind.Cash)
                     && ((payment.Status == PaymentStatus.Completed && payment.CompletedAt >= @from && payment.CompletedAt < to)
                      || (payment.Status == PaymentStatus.Accepted && payment.AcceptedAt >= @from && payment.AcceptedAt < to))
                  select (long?)payment.AmountKopecks)
            .SumAsync(cancellationToken) ?? 0;

    // D52-X66 — the same join as SumReceivedByPayeeInWindowAsync: a Payment row carries only a tenant, its order carries the payee. Fluent Join for the reason
    // GetByPayeeInWindowAsync gives (`from` is a parameter here). CompletedAt is kept when a charge is refunded later, so the refunded charge still counts.
    public Task<int> CountOnlineTakenByPayeeInWindowAsync(
        ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => _db.Payments
            .Join(_db.Orders, payment => payment.OrderId, order => order.Id, (payment, order) => new { payment, order })
            .Where(x => x.order.Payee.Kind == payee.Kind && x.order.Payee.Id == payee.Id
                     && x.payment.Kind == SettlementKind.Charge
                     && (x.payment.Provider == PaymentProvider.Monobank || x.payment.Provider == PaymentProvider.LiqPay)
                     && x.payment.CompletedAt >= from && x.payment.CompletedAt < to)
            .CountAsync(cancellationToken);

    public Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken cancellationToken)
    {
        var query = _db.Payments.Where(p => p.TenantId == tenantId);
        if (status.HasValue) query = query.Where(p => p.Status == status.Value);
        return query.CountAsync(cancellationToken);
    }

    public Task<int> CountByTenantAndProviderAsync(TenantId tenantId, PaymentProvider provider, PaymentStatus? status, CancellationToken cancellationToken)
    {
        var query = _db.Payments.Where(p => p.TenantId == tenantId && p.Provider == provider);
        if (status.HasValue) query = query.Where(p => p.Status == status.Value);
        return query.CountAsync(cancellationToken);
    }

    // #4544 — a join, because "is money in flight on this rail?" is a question about the ORDER's payee and
    // the payment rows carry only a tenant. Kept as one query rather than two reads so a payment created
    // between them cannot slip past the guard.
    public Task<int> CountBlockingPendingForPayeeAsync(
        ConnectionOwner payee, PaymentProvider provider, bool credentialProven, CancellationToken cancellationToken)
        => (from payment in _db.Payments
            join order in _db.Orders on payment.OrderId equals order.Id
            where payment.Provider == provider
               && payment.Status == PaymentStatus.Pending
               // #4601 — an UNPROVEN credential can only have money in flight on a row the provider itself
               // acknowledged; both markers are stamped by the provider's own answer, never by us signing
               // something locally. LiqPay has no such marker (its row predates any contact), which is the
               // whole of the reported lockout.
               && (credentialProven
                    || payment.MonobankInvoiceId != null
                    || payment.PosOperationToken != null
                    // A refund attempt is a DIRECT provider call that has already been made (DEC-069-A);
                    // it exists only because a charge settled, so it is money in flight whatever the
                    // connection's current stamp says — rotation clears that stamp, the refund does not.
                    || payment.Kind == SettlementKind.Refund)
               && order.Payee.Kind == payee.Kind
               && order.Payee.Id == payee.Id
            select payment.Id)
           .CountAsync(cancellationToken);

    // Oldest first, and bounded: a backlog that has built up over an outage drains across several ticks
    // instead of loading every stale row of every tenant into one transaction.
    public async Task<IReadOnlyList<Payment>> GetStalePendingAsync(
        DateTimeOffset createdBefore, int take, CancellationToken cancellationToken)
        => await _db.Payments
            // #10905 — never a Refund attempt: its outcome is unknown, not abandoned (see ExpireStalePaymentsHandler). Filtered here too so old refund
            // rows, which stay Pending until a reconciler resolves them, cannot fill the batch and starve the charges behind them.
            .Where(p => p.Status == PaymentStatus.Pending && p.Kind != SettlementKind.Refund && p.CreatedAt < createdBefore)
            .OrderBy(p => p.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    // Not Monobank-only (code review on #5808 caught this): ExpireStalePaymentsCommand's 24h Ttl reaps a
    // Pending row to Expired regardless of provider — a LiqPay one after asking LiqPay (#12366). A booking made far enough ahead
    // (FinalReminderLeadTime's window opening more than 24h after CreatedAt) would hit the exact same
    // "Expired drops out of every future sweep" failure #5808 was filed for, just for LiqPay instead of
    // Monobank, if this stayed provider-scoped.
    public async Task<IReadOnlyList<Payment>> GetReminderCandidatesAsync(
        DateTimeOffset createdBefore, DateTimeOffset expiredNotBefore, int take, CancellationToken cancellationToken)
        => await _db.Payments
            .Where(p => p.CreatedAt < createdBefore
                     && (p.Status == PaymentStatus.Pending
                         || (p.Status == PaymentStatus.Expired
                             && p.ExpiredAt != null && p.ExpiredAt >= expiredNotBefore)))
            .OrderBy(p => p.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetLapsedFailuresAsync(
        DateTimeOffset failedBefore, int take, CancellationToken cancellationToken)
        => await _db.Payments
            .Where(p => p.Status == PaymentStatus.Failed
                     && p.FailureLapsedAt == null
                     && p.FailedAt != null && p.FailedAt < failedBefore)
            .OrderBy(p => p.FailedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetRefundOwedAsync(int skip, int take, CancellationToken cancellationToken)
        => await _db.Payments
            .Where(p => p.Status == PaymentStatus.RefundOwed)
            .OrderBy(p => p.RefundOwedAt).ThenBy(p => p.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(
        DateTimeOffset createdBefore, int take, CancellationToken cancellationToken)
        => await _db.Payments
            // #10905 (audit M6) — a Tap-to-Phone refund is asked about by its own sweep (GetStuckTerminalRefundsAsync); this one has no refund provider for
            // it, so it warned «no refund provider» for it every tick. Since the expiry sweep stopped touching refund attempts (H3) that warning would repeat for
            // as long as the attempt stays Pending, and the row would sit at the head of this oldest-first batch.
            .Where(p => p.Kind == SettlementKind.Refund && p.Status == PaymentStatus.Pending && p.CreatedAt < createdBefore
                     && p.Provider != PaymentProvider.MonobankTerminal
                     // #10937 layer 7 — an attempt flagged unconfirmed is the host's to settle; the sweep no longer asks.
                     && p.RefundUnconfirmedAt == null)
            .OrderBy(p => p.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<Payment?> FindUnconfirmedRefundOfAsync(TenantId tenantId, PaymentId originalId, CancellationToken cancellationToken)
        => _db.Payments.FirstOrDefaultAsync(
            p => p.TenantId == tenantId && p.Kind == SettlementKind.Refund && p.RefundOfPaymentId == originalId
                 && p.Status == PaymentStatus.Pending && p.RefundUnconfirmedAt != null,
            cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetStuckMonobankInvoicesAsync(
        DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken cancellationToken)
        => await _db.Payments
            .Where(p => p.Kind == SettlementKind.Charge
                     && p.Status == PaymentStatus.Pending
                     && p.Provider == PaymentProvider.Monobank
                     && p.MonobankInvoiceId != null
                     && p.CreatedAt < createdBefore
                     && p.CreatedAt >= createdNotBefore)
            .OrderBy(p => p.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetStuckTerminalChargesAsync(
        DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken cancellationToken)
        => await _db.Payments
            .Where(p => p.Kind == SettlementKind.Charge
                     && p.Status == PaymentStatus.Pending
                     && p.Provider == PaymentProvider.MonobankTerminal
                     && p.PosOperationToken != null
                     && p.CreatedAt < createdBefore
                     && p.CreatedAt >= createdNotBefore)
            .OrderBy(p => p.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetStuckTerminalRefundsAsync(
        DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken cancellationToken)
        => await _db.Payments
            .Where(p => p.Kind == SettlementKind.Refund
                     && p.Status == PaymentStatus.Pending
                     && p.Provider == PaymentProvider.MonobankTerminal
                     && p.PosOperationToken != null
                     // #12401 — flagged unconfirmed: the host's to settle, the sweep no longer asks. #12415 (D52-X73 п. 2) — unless the bank said «success» and has yet to name the sum.
                     && (p.RefundUnconfirmedAt == null || (p.RefundSuccessWithoutAmount && p.ReportedRefundKopecks == null))
                     && p.CreatedAt < createdBefore
                     && p.CreatedAt >= createdNotBefore)
            // The flagged ones may stay for good: they take only the places the others leave in the batch.
            .OrderBy(p => p.RefundUnconfirmedAt != null)
            .ThenBy(p => p.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetByClientAsync(PaymentClientId clientId, CancellationToken cancellationToken)
        => await _db.Payments
            .Where(p => p.ClientId == clientId)
            .ToListAsync(cancellationToken);

    // #11061 — a person's rows: the client kind is matched WITH the id (a CRM client and a platform actor are both Guids), and the list holds plain Guids because a Contains over the
    // converted value object translates only against a real database. The payee is read through the order, as GetByPayeeInWindowAsync does.
    public async Task<IReadOnlyList<PersonSettlement>> GetByPersonAsync(
        Guid personActorId, IReadOnlyCollection<Guid> crmClientIds, CancellationToken cancellationToken)
    {
        var crmIds = crmClientIds.ToList();
        var rows = await _db.Payments
            .Join(_db.Orders, payment => payment.OrderId, order => order.Id, (payment, order) => new { payment, order })
            .Where(x => (x.payment.ClientId.Kind == PaymentClientKind.CrmClient && crmIds.Contains(x.payment.ClientId.Value))
                     || (x.payment.ClientId.Kind == PaymentClientKind.PlatformActor && x.payment.ClientId.Value == personActorId)
                     // #11596 — money recorded by hand before the fix carries the person's id under the CRM kind; the debt it settles is theirs, and that is what proves whose id it is.
                     || (x.order.ClientId.Kind == PaymentClientKind.PlatformActor && x.order.ClientId.Value == personActorId && x.payment.ClientId.Value == personActorId))
            .Select(x => new { x.payment, PayeeKind = x.order.Payee.Kind, PayeeId = x.order.Payee.Id })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(r => new PersonSettlement(r.payment, r.PayeeKind, r.PayeeId)).ToList();
    }

    // #6293 — same join shape as CountBlockingPendingForPayeeAsync above: a Payment row carries only a
    // tenant, so "this payee's payments" has to be asked through the order it settles. Fluent Join, not
    // query syntax: this method's own parameters are named `from`/`to`, and `from` is also the query
    // syntax keyword that opens a clause — a nested `from` there parses as a new query, not this
    // parameter.
    public async Task<IReadOnlyList<Payment>> GetByPayeeInWindowAsync(
        ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.Payments
            .Join(_db.Orders, payment => payment.OrderId, order => order.Id, (payment, order) => new { payment, order })
            .Where(x => ((x.payment.CreatedAt >= from && x.payment.CreatedAt <= to) || x.payment.Status == PaymentStatus.RefundOwed)
                     && x.order.Payee.Kind == payee.Kind && x.order.Payee.Id == payee.Id)
            .OrderByDescending(x => x.payment.CreatedAt)
            .Select(x => x.payment)
            .ToListAsync(cancellationToken);

    public Task AddAsync(Payment payment, CancellationToken cancellationToken)
    {
        _db.Payments.Add(payment);
        return Task.CompletedTask;
    }

    // The pending-refund slot is the authoritative guard of a refund attempt (SettleRefund and
    // StartMonobankTerminalRefund both read-then-insert, and nothing serialises the two), so the loser of
    // that race is answered here with the documented key instead of a raw DbUpdateException (#8696).
    // Thrown rather than returned as a bool because both refund handlers save through this member and
    // their callers already translate payment.* keys; the scope is abandoned exactly as for a false from
    // TrySaveChangesAsync. Matching the constraint name keeps any other unique violation a 500.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (IsDuplicatePendingRefund(ex))
        {
            throw new InvalidOperationException("payment.refund_already_pending", ex);
        }
    }

    /// <summary>See <see cref="IPaymentRepository.TrySaveChangesAsync"/> for why this answers at the save.</summary>
    public async Task<bool> TrySaveChangesAsync(Payment payment, CancellationToken cancellationToken)
    {
        // Snapshot the caller's own Added entries BEFORE the commit, because the outbox interceptor adds
        // its rows during SaveChanges — and those are what get dropped when the commit then loses.
        // Payment.Create raises PaymentCreated, so a losing attempt would otherwise leave rows describing
        // a payment that does not exist, and the next commit on this scope would publish them. Detaching
        // every Added entry instead would throw away work another caller in the same scope is holding.
        //
        // This does NOT make the context clean again, and the interface says so: the drain has already
        // called ClearDomainEvents() on every carrier, so dropping these rows loses any event raised by
        // an aggregate OTHER than the payment. Publishing an event for a payment that does not exist is
        // the worse of the two, which is why the drop stays — but a false answer means abandon the scope.
        var before = new HashSet<object>(
            _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).Select(e => e.Entity),
            ReferenceEqualityComparer.Instance);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (IsDuplicateOrderId(ex))
        {
            foreach (var added in _db.ChangeTracker.Entries()
                         .Where(e => e.State == EntityState.Added && !before.Contains(e.Entity))
                         .ToList())
                added.State = EntityState.Detached;

            // And the caller's own payment, named rather than guessed at: it was never written, and
            // leaving it Added would put it into whatever commits on this scope next — an insert already
            // refused once. Detaching every Added payment would be the guess, and in a scoped context
            // that is another caller's work.
            _db.Entry(payment).State = EntityState.Detached;

            return false;
        }
    }

    /// <summary>See <see cref="IPaymentRepository.DiscardUnsaved"/> for the contract.</summary>
    public void DiscardUnsaved()
    {
        foreach (var entry in _db.ChangeTracker.Entries().Where(e => e.State != EntityState.Unchanged).ToList())
            entry.State = EntityState.Detached;
    }

    /// <summary>See <see cref="IPaymentRepository.TrySaveConcurrentlyAsync(Payment, CancellationToken)"/> for the contract.</summary>
    public Task<bool> TrySaveConcurrentlyAsync(Payment payment, CancellationToken cancellationToken)
        => TrySaveConcurrentlyAsync([payment], cancellationToken);

    /// <summary>See <see cref="IPaymentRepository.TrySaveConcurrentlyAsync(IReadOnlyCollection{Payment}, CancellationToken)"/> for the contract.</summary>
    public async Task<bool> TrySaveConcurrentlyAsync(IReadOnlyCollection<Payment> payments, CancellationToken cancellationToken)
    {
        var before = new HashSet<object>(
            _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).Select(e => e.Entity),
            ReferenceEqualityComparer.Instance);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Same detach discipline as TrySaveChangesAsync's duplicate-order-id catch: drop only what
            // THIS attempt added (the payments' own outbox rows), never every Added entry — a scope may
            // be holding another caller's pending work (e.g. LiqPay's connection.MarkVerified stamp,
            // which is untouched by Payment's concurrency token and stays tracked for a caller's retry).
            foreach (var added in _db.ChangeTracker.Entries()
                         .Where(e => e.State == EntityState.Added && !before.Contains(e.Entity))
                         .ToList())
                added.State = EntityState.Detached;

            // EVERY payment in this unit of work is detached, not only whichever one's xmin actually
            // conflicted — DbUpdateConcurrencyException does not cheaply say which entry lost, and leaving
            // the others tracked as Modified would poison whatever commits on this scope next.
            foreach (var payment in payments)
                _db.Entry(payment).State = EntityState.Detached;

            return false;
        }
    }

    // ONLY the order-id index answers false. This transaction carries the payment, the connection's
    // verification stamp and the outbox rows, so a blanket unique-violation catch would report
    // `payment.order_id_exists` for a collision that had nothing to do with the order id — a wrong answer
    // wearing a handled one's clothes. Matching on the constraint name is what keeps the bool meaning
    // exactly what its caller translates it into.
    private static bool IsDuplicatePendingRefund(DbUpdateException ex)
        => ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "uq_payments_pending_refund",
        };

    private static bool IsDuplicateOrderId(DbUpdateException ex)
        => ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "uq_payments_tenant_order_id",
        };
}
