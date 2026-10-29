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
    private Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? _ownedTransaction;

    public OrderRepository(PaymentsDbContext db) => _db = db;

    public Task LockSubjectAsync(TenantId tenantId, string subjectRef, CancellationToken cancellationToken)
        => AcquireAdvisoryLockAsync($"order-subject:{tenantId.Value}:{subjectRef}", cancellationToken);

    public Task LockOrderAsync(TenantId tenantId, OrderId orderId, CancellationToken cancellationToken)
        => AcquireAdvisoryLockAsync($"order:{tenantId.Value}:{orderId.Value}", cancellationToken);

    private async Task AcquireAdvisoryLockAsync(string key, CancellationToken cancellationToken)
    {
        if (!_db.Database.IsNpgsql())
            return;

        // The lock lives as long as a transaction, so one must exist: use the caller's, or open one that SaveChangesAsync commits.
        if (_db.Database.CurrentTransaction is null)
            _ownedTransaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await _db.Database
            .ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken)
            .ConfigureAwait(false);
    }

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
            // INV-PAY-040 (#9066) — a practitioner's order under this venue's tenant is not the venue's debt to record.
            .Where(o => o.TenantId == tenantId && o.CreatedAt >= from && o.CreatedAt <= to
                        && o.Payee.Kind == ConnectionOwnerKind.Studio && o.Payee.Id == tenantId.Value)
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

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (_ownedTransaction is not null)
        {
            await _ownedTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            await _ownedTransaction.DisposeAsync().ConfigureAwait(false);
            _ownedTransaction = null;
        }
    }
}
