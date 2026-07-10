using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class PaymentsDbContext : DbContext
{
    public PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : base(options) { }

    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentProviderConnection> PaymentProviderConnections => Set<PaymentProviderConnection>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<PaymentProviderConnection>(b =>
        {
            b.ToTable("payment_provider_connections", "payments");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id)
             .HasConversion(id => id.Value, raw => new PaymentProviderConnectionId(raw))
             .HasColumnName("id");
            b.Property(c => c.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(c => c.Provider).HasColumnName("provider");
            b.Property(c => c.Status).HasColumnName("status");
            b.Property(c => c.CredentialRef)
             .HasConversion(c => c.CipherText, raw => new ProviderCredential(raw))
             .HasColumnName("credential_ciphertext");
            b.Property(c => c.CredentialVersion).HasColumnName("credential_version");
            b.ComplexProperty(c => c.PayoutDestination, p =>
            {
                p.IsRequired(false);
                p.Property(d => d.MaskedAccountDisplay).HasColumnName("payout_masked_account_display").HasMaxLength(128);
                p.Property(d => d.RecipientDisplayName).HasColumnName("payout_recipient_display_name").HasMaxLength(256);
            });
            b.Property(c => c.ConnectedByUserId).HasColumnName("connected_by_user_id");
            b.Property(c => c.ConnectedAt).HasColumnName("connected_at");
            b.Property(c => c.UpdatedAt).HasColumnName("updated_at");
            b.Property(c => c.DisconnectedAt).HasColumnName("disconnected_at");
            b.Property(c => c.LastVerifiedAt).HasColumnName("last_verified_at");
            b.Ignore(c => c.DomainEvents);

            b.HasIndex(nameof(PaymentProviderConnection.TenantId), nameof(PaymentProviderConnection.Provider))
             .IsUnique()
             .HasDatabaseName("uq_payment_provider_connections_tenant_provider");
        });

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
