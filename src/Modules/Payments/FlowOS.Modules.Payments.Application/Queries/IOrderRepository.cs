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

    Task AddAsync(Order order, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
