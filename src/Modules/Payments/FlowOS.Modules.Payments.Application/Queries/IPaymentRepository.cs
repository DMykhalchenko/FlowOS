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
    Task AddAsync(Payment payment, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
