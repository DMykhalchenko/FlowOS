using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public interface IPaymentRepository
{
    Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<Payment?> FindByOrderIdAsync(TenantId tenantId, string orderId, CancellationToken cancellationToken);
    Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken cancellationToken);

    // A time WINDOW rather than a page (#2479): the «Оплати» feed cell shows a span of time — pending
    // above «зараз», settled history below — and narrows it by date, instead of paging an unbounded
    // table. Every status; the caller decides what each one means.
    Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken cancellationToken);

    // #3417 — every tenant's stale Pending rows, for the expiry sweep. Cross-tenant BY DESIGN and the only
    // write path here that is: the sweep is a platform job with no tenant in context, the same shape as
    // FindByMonobankInvoiceIdAsync (a callback arrives naming an invoice, not a tenant). Every row it
    // returns still carries its own TenantId, and Payment.Expire touches nothing but that row's own state,
    // so no data crosses a tenant boundary — only the QUERY does.
    Task<IReadOnlyList<Payment>> GetStalePendingAsync(DateTimeOffset createdBefore, int take, CancellationToken cancellationToken);
    Task AddAsync(Payment payment, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
