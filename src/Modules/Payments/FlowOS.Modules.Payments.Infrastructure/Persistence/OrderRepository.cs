// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class OrderRepository : IOrderRepository
{
    private readonly PaymentsDbContext _db;
    public OrderRepository(PaymentsDbContext db) => _db = db;

    public Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Orders.FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, cancellationToken);

    // The subject list is a PostgreSQL text[] mapped from the aggregate's private backing field, so the
    // match is `<value> = ANY(subject_refs)` and is served by the GIN index on that column. Addressed
    // through EF.Property because the aggregate exposes the list read-only and EF maps the field.
    public Task<Order?> FindBySubjectRefAsync(TenantId tenantId, string subjectRef, CancellationToken cancellationToken)
        => _db.Orders.FirstOrDefaultAsync(
            o => o.TenantId == tenantId && EF.Property<List<string>>(o, "_subjectRefs").Contains(subjectRef),
            cancellationToken);

    public async Task<IReadOnlyList<Order>> GetByTenantInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.Orders
            .Where(o => o.TenantId == tenantId && o.CreatedAt >= from && o.CreatedAt <= to)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Order>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => await _db.Orders
            .Where(o => o.TenantId == tenantId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    // The "no attempt ever" half is an anti-join against Payments, not a status filter, and that is the
    // whole difference from the sweeps on the Payment side: those read `.Where(p => p.Status == ...)`, so
    // an order with ZERO payment rows matches none of them — there is no row for a predicate to be true
    // of. Ordered oldest-first so a backlog drains deterministically rather than starving the earliest.
    //
    // #3991 — the subject filter matches the LAST element of subject_refs, not any element, because that
    // is the ref the announcement will carry (Order.CurrentSubjectRef). An order repointed onto a new
    // subject stands for that one now; matching the whole array would let a retired ref decide.
    //
    // The window is still measured from CreatedAt, which a repoint does not reset — so an old order
    // repointed ACROSS kinds onto an announced subject is past its window the moment it arrives and is
    // announced on the next tick, however fresh that checkout is. Unreachable today: RescheduleClient is
    // the only caller of RepointOrderSubjectCommand and it repoints booking→booking, which this filter
    // excludes at both ends. A cross-kind repoint caller must reset the window (or refuse to announce
    // inside it) before it ships.
    public async Task<IReadOnlyList<Order>> GetUnattemptedAsync(
        DateTimeOffset createdBefore, IReadOnlyList<string> subjectPrefixes, int take,
        CancellationToken cancellationToken)
        => await _db.Orders
            .Where(o => o.VoidedAt == null
                     && o.AttemptLapsedAt == null
                     && o.AmountDueKopecks > 0
                     && o.CreatedAt < createdBefore
                     && subjectPrefixes.Any(prefix =>
                            EF.Property<List<string>>(o, "_subjectRefs")[
                                EF.Property<List<string>>(o, "_subjectRefs").Count - 1].StartsWith(prefix))
                     // TenantId is carried into the anti-join for the index, not for correctness: a payment
                     // always shares its order's tenant. ix_payments_tenant_order_id is (TenantId, OrderId),
                     // so matching on OrderId alone leaves the leading column unbound and the subquery
                     // degrades to a seq scan of payments on every one of these sweeps.
                     && !_db.Payments.Any(p => p.TenantId == o.TenantId && p.OrderId == o.Id))
            .OrderBy(o => o.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    // #5952 — one grouped read for both halves of the ledger, in SQL, with no order materialised.
    //
    // The inner Sum restates SettlementLine.SettledKopecks: CreditOwed contributes nothing whatever its
    // status; a Refund subtracts; only Completed/Accepted/RefundOwed have landed (Pending, Failed and
    // Expired settle nothing — an attempt in flight is not a payment). A voided order reads zero by the
    // aggregate's own rule, so it is excluded here rather than arriving as a phantom debt.
    public async Task<OrderBalanceCounts> CountOutstandingAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var balances = _db.Orders
            .Where(o => o.TenantId == tenantId && o.VoidedAt == null)
            .Select(o => new
            {
                Outstanding = o.AmountDueKopecks - _db.Payments
                    .Where(p => p.TenantId == tenantId && p.OrderId == o.Id)
                    .Sum(p => p.Kind == SettlementKind.CreditOwed
                        ? 0L
                        : p.Status == PaymentStatus.Completed
                          || p.Status == PaymentStatus.Accepted
                          || p.Status == PaymentStatus.RefundOwed
                            ? (p.Kind == SettlementKind.Refund ? -p.AmountKopecks : p.AmountKopecks)
                            : 0L),
                // #3638 — is somebody already settling this one? Only the SETTLING kinds count as an
                // attempt: a Refund or CreditOwed row in flight documents money going the other way.
                InFlight = _db.Payments.Any(p => p.TenantId == tenantId
                    && p.OrderId == o.Id
                    && p.Status == PaymentStatus.Pending
                    && (p.Kind == SettlementKind.Charge
                        || p.Kind == SettlementKind.Cash
                        || p.Kind == SettlementKind.Comp
                        || p.Kind == SettlementKind.WriteOff)),
            });

        // GroupBy(_ => 1) groups every row into a single, constant-keyed group, so this query returns at
        // most one row — Single(OrDefault) says that honestly; First(OrDefault) would make EF warn that
        // the result is unordered, which is misleading here since there is never more than one to pick.
        var counts = await balances
            .GroupBy(_ => 1)
            .Select(g => new
            {
                // A debt whose settlement is already running is NOT counted: the cell drops that row and
                // shows the Pending payment instead, which the payment half of the badge already counts.
                Outstanding = g.Count(x => x.Outstanding > 0 && !x.InFlight),
                // An over-settlement is money that has already landed twice, so an attempt in flight says
                // nothing about it — no exclusion here, deliberately.
                OverSettled = g.Count(x => x.Outstanding < 0),
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return counts is null ? default : new OrderBalanceCounts(counts.Outstanding, counts.OverSettled);
    }

    public async Task<IReadOnlyList<Order>> GetByClientAsync(PaymentClientId clientId, CancellationToken cancellationToken)
        => await _db.Orders
            .Where(o => o.ClientId == clientId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    // #6293 — ix_orders_payee_created_at (payee_kind, payee_id, created_at) serves this; EF cannot
    // declare an index on a ComplexProperty's own members (see the OnModelCreating comment beside
    // Order.Payee's mapping), so the index is owned by its migration and invisible to the model snapshot.
    public async Task<IReadOnlyList<Order>> GetByPayeeInWindowAsync(
        ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.Orders
            .Where(o => o.Payee.Kind == payee.Kind && o.Payee.Id == payee.Id
                     && o.CreatedAt >= from && o.CreatedAt <= to)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Order>> GetByPayeeAsync(ConnectionOwner payee, CancellationToken cancellationToken)
        => await _db.Orders
            .Where(o => o.Payee.Kind == payee.Kind && o.Payee.Id == payee.Id)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(Order order, CancellationToken cancellationToken)
    {
        _db.Orders.Add(order);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
