// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class PaymentRepository : IPaymentRepository
{
    private readonly PaymentsDbContext _db;
    public PaymentRepository(PaymentsDbContext db) => _db = db;

    public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Payments.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, cancellationToken);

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
    public async Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.Payments
            .Where(p => p.TenantId == tenantId && p.CreatedAt >= from && p.CreatedAt <= to)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(cancellationToken);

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
            .Where(p => p.Status == PaymentStatus.Pending && p.CreatedAt < createdBefore)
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

    public async Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(
        DateTimeOffset createdBefore, int take, CancellationToken cancellationToken)
        => await _db.Payments
            .Where(p => p.Kind == SettlementKind.Refund && p.Status == PaymentStatus.Pending && p.CreatedAt < createdBefore)
            .OrderBy(p => p.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task AddAsync(Payment payment, CancellationToken cancellationToken)
    {
        _db.Payments.Add(payment);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
