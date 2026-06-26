using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class PaymentsDbContext : DbContext
{
    public PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : base(options) { }

    public DbSet<Payment> Payments => Set<Payment>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Payment>(b =>
        {
            b.ToTable("payments", "payments");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new PaymentId(raw))
             .HasColumnName("id");
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(p => p.ClientId)
             .HasConversion(id => id.Value, raw => new PaymentClientId(raw))
             .HasColumnName("client_id");
            b.Property(p => p.OrderId).HasColumnName("order_id").HasMaxLength(128);
            b.Property(p => p.AmountKopecks).HasColumnName("amount_kopecks");
            b.Property(p => p.Description).HasColumnName("description").HasMaxLength(512);
            b.Property(p => p.Status).HasColumnName("status");
            b.Property(p => p.CallbackData).HasColumnName("callback_data");
            b.Property(p => p.FailureCode).HasColumnName("failure_code").HasMaxLength(128);
            b.Property(p => p.ClientDisplayName).HasColumnName("client_display_name").HasMaxLength(256);
            b.Property(p => p.AcceptedAt).HasColumnName("accepted_at");
            b.Property(p => p.AcceptedMethod).HasColumnName("accepted_method").HasMaxLength(32);
            b.Property(p => p.RefundReason).HasColumnName("refund_reason").HasMaxLength(512);
            b.Property(p => p.MonobankInvoiceId)
             .HasConversion(id => id.HasValue ? id.Value.Value : null, raw => raw != null ? new MonobankInvoiceId(raw) : (MonobankInvoiceId?)null)
             .HasColumnName("monobank_invoice_id")
             .HasMaxLength(64);
            b.HasIndex(nameof(Payment.MonobankInvoiceId))
             .IsUnique()
             .HasFilter("monobank_invoice_id IS NOT NULL")
             .HasDatabaseName("uq_payments_monobank_invoice_id");
            b.Property(p => p.CreatedAt).HasColumnName("created_at");
            b.Property(p => p.CompletedAt).HasColumnName("completed_at");
            b.Property(p => p.FailedAt).HasColumnName("failed_at");
            b.Property(p => p.RefundedAt).HasColumnName("refunded_at");
            b.Ignore(p => p.DomainEvents);

            b.HasIndex(nameof(Payment.TenantId)).HasDatabaseName("ix_payments_tenant_id");
            b.HasIndex(nameof(Payment.TenantId), nameof(Payment.OrderId))
             .IsUnique()
             .HasDatabaseName("uq_payments_tenant_order_id");
        });
    }
}
