// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Orders;

// ADR-0017 — every path that records a settlement needs the order it settles, and every one of them
// reaches that order the same way: by the opaque subject reference the caller already holds. Four command
// handlers do this (LiqPay checkout, monobank invoice, POS charge, offline receipt), and a copy each is
// four chances for them to disagree about when an order is created.
//
// It does NOT save: the order and the settlement row that follows it must land in one transaction, so the
// caller's own SaveChanges is what commits both.
public sealed class OrderProvisioner
{
    private readonly IOrderRepository _orders;

    public OrderProvisioner(IOrderRepository orders) => _orders = orders;

    // The order as it already stands, or null. Callers that must know WHO the money is owed to before
    // they are willing to create anything (a checkout resolves its provider credential first — #3408)
    // read the payee from here rather than re-deriving it: the payee was fixed with the amount when the
    // obligation was created, and a later read of the slot can disagree with it.
    public Task<Order?> FindAsync(TenantId tenantId, string subjectRef, CancellationToken cancellationToken)
        => _orders.FindBySubjectRefAsync(tenantId, subjectRef, cancellationToken);

    public async Task<Order> EnsureAsync(
        TenantId tenantId, ConnectionOwner payee, PaymentClientId clientId, string subjectRef,
        long amountDueKopecks, string description, CancellationToken cancellationToken, string? clientDisplayName = null,
        DateTimeOffset? payByUtc = null)
    {
        // #9172 — find-then-insert raced: a guest paying straight after booking (the invoice) and the outbox's
        // OrderOnBookingConfirmedHandler each found no order and each inserted one, 3–200 ms apart, four times on
        // prod; the payment settled one and the other read as owed. The lock serialises the two: the second waits
        // for the first to commit, then finds its order. It is held until the caller's save, whichever repository
        // makes it (PaymentsDbContext owns it), so the order and its settlement still land in one transaction.
        await _orders.LockSubjectAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);

        // An existing order is returned AS IT STANDS — the amount due is fixed when the order is created
        // and a later settlement attempt does not restate it. Changing what is owed is a decision, not a
        // side effect of opening a second attempt against it.
        var existing = await _orders.FindBySubjectRefAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return existing;

        var order = Order.Create(tenantId, payee, clientId, subjectRef, amountDueKopecks, description, DateTimeOffset.UtcNow, clientDisplayName, payByUtc);
        await _orders.AddAsync(order, cancellationToken).ConfigureAwait(false);
        return order;
    }
}
