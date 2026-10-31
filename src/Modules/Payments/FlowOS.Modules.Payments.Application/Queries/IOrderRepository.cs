// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public interface IOrderRepository
{
    Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken cancellationToken);

    // The order that stands — or once stood — for this subject. Tenant-scoped like every other read here;
    // the subject reference is opaque to Payments, so this is a string match and nothing more.
    Task<Order?> FindBySubjectRefAsync(TenantId tenantId, string subjectRef, CancellationToken cancellationToken);

    // #7329 (A7) - serialises the decisions about ONE order by its subject, so «at most one manual reminder per order per 24 hours» holds when
    // two hosts press «Нагадати» at the same moment (or one host taps twice): both would read «not asked yet» and both would announce it.
    // Call it BEFORE reading the order: it opens the unit of work if there is none and takes a transaction-scoped lock on (tenant, subject),
    // held until SaveChangesAsync commits, so the second request waits and then sees the first. A provider with no such lock (the in-memory
    // fakes) keeps this no-op default. The lock lives as long as the scope's context, so a refusal that throws after it releases it when that
    // per-operation scope ends - which is how the Web layer resolves this repository.
    Task LockSubjectAsync(TenantId tenantId, string subjectRef, CancellationToken cancellationToken) => Task.CompletedTask;

    // #9011 - the same lock, keyed on the order's id for a command that names the order and not its subject (RecordRefundCommand): «what is still
    // refundable» is read from the ledger and the refund row is written after it, so two refunds of one excess need to take turns. Taken BEFORE any read, so
    // the order is not first read to learn a subject that a repoint could change between two requests. Same contract as LockSubjectAsync - it opens the unit of
    // work if there is none, holds until SaveChangesAsync commits, and is a no-op for a provider without it.
    Task LockOrderAsync(TenantId tenantId, OrderId orderId, CancellationToken cancellationToken) => Task.CompletedTask;

    // #9172 - the locks above are committed by the NEXT save on the scope, whichever repository makes it. A caller whose scope outlives one
    // unit of work (an outbox handler: one drain batch shares a scope) and that can throw between the lock and the save calls this on the way
    // out: the lock is released and what the unit tracked is dropped, so neither the lock nor an unsaved order reaches the batch's next save.
    Task AbandonUnitOfWorkAsync() => Task.CompletedTask;

    // #3478 — the orders opened inside a window, for the money view that must show what is OWED and not
    // only what was received. Returned whole (settled ones included) because outstanding-ness is DERIVED
    // from the order's settlements (ADR-0017: paid-state is never stored), so it cannot be a WHERE clause
    // here without the ledger to compare against.
    Task<IReadOnlyList<Order>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #3782 — every order for the tenant, unbounded by time. An over-settled order (a double-collected
    // credit) does not become less real for being old, and the report that finds it must not have a
    // window it can silently age out of the way the feed's own display window does.
    Task<IReadOnlyList<Order>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #3988 — the orders opened before `createdBefore` that have NO settlement row at all and have not
    // already been announced. Platform-wide, not tenant-scoped, for the reason every sweep here is: no
    // tenant is in context when a timer fires, and each row is judged against its own state only.
    //
    // Zero-amount orders are excluded. A free class's order is a deliberate tombstone (#3656) — it exists
    // precisely so a later caller cannot invent a debt against it, and it will never have a settlement
    // row because there is nothing to settle. Sweeping those would announce an abandonment on every
    // order that is working exactly as designed.
    //
    // #3991 — and narrowed to orders whose CURRENT subject ref starts with one of `subjectPrefixes`: the
    // kinds somebody upstairs is actually listening for. Without it every unpaid book-then-pay booking —
    // a seat the studio will settle at the desk, working exactly as designed — produced an outbox row that
    // no subscriber claimed, forever. The prefixes stay opaque strings here; see
    // UnattemptedOrderSweepOptions for why the list arrives from the composition root.
    Task<IReadOnlyList<Order>> GetUnattemptedAsync(
        DateTimeOffset createdBefore,
        IReadOnlyList<string> subjectPrefixes,
        int take,
        CancellationToken cancellationToken);

    // #6093, DEC-137 §4/§6 — every order this PLATFORM ACTOR is billed under, across every tenant they
    // have ever paid in. Platform-wide like GetUnattemptedAsync above, for the same reason: an operator
    // account merge has no tenant in context, and PlatformActorId is tenant-less (DEC-011 (only its InstructorAssignment part is DEC-031's)).
    Task<IReadOnlyList<Order>> GetByClientAsync(PaymentClientId clientId, CancellationToken cancellationToken);

    // #6293 — the PAYEE's analog of GetByTenantInWindowAsync: the orders opened inside a window that
    // THIS payee is owed on, cross-tenant by construction. A hoteling teacher's Order.Payee is fixed to
    // them (ConnectionOwner.Practitioner) while Order.TenantId still names whichever studio the class
    // happened at, so one payee can carry rows under many different tenants — the same shape
    // GetByClientAsync already reads for PaymentClientId, applied to who is OWED rather than who owes.
    Task<IReadOnlyList<Order>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #6293 — the payee's analog of GetByTenantAsync: every order this payee has ever been owed on,
    // unbounded by time. GetOverSettledOrdersByPayeeQuery's source — an over-settled order does not
    // become less real for being old, matching GetByTenantAsync's own reasoning.
    Task<IReadOnlyList<Order>> GetByPayeeAsync(ConnectionOwner payee, CancellationToken cancellationToken);

    Task AddAsync(Order order, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
