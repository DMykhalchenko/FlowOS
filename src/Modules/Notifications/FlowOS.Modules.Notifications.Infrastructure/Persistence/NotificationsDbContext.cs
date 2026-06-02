using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationsDbContext : DbContext
{
    public NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : base(options) { }

    public DbSet<NotificationRequest> Notifications => Set<NotificationRequest>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<NotificationRequest>(b =>
        {
            b.ToTable("notification_requests", "notifications");
            b.HasKey(n => n.Id);
            b.Property(n => n.Id)
             .HasConversion(id => id.Value, raw => new NotificationId(raw))
             .HasColumnName("id");
            b.Property(n => n.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(n => n.Channel).HasColumnName("channel");
            b.Property(n => n.TemplateKey).HasColumnName("template_key").HasMaxLength(128);
            b.Property(n => n.RecipientRef).HasColumnName("recipient_ref").HasMaxLength(256);
            b.Property(n => n.CorrelationKey).HasColumnName("correlation_key").HasMaxLength(256);
            b.Property(n => n.Status).HasColumnName("status");
            b.Property(n => n.RequestedAtUtc).HasColumnName("requested_at_utc");
            b.Property(n => n.DeliveredAtUtc).HasColumnName("delivered_at_utc");
            b.Property(n => n.FailedAtUtc).HasColumnName("failed_at_utc");
            b.Property(n => n.FailureCode).HasColumnName("failure_code").HasMaxLength(128);
            b.Property(n => n.ProviderMessageId).HasColumnName("provider_message_id").HasMaxLength(256);
            b.Property(n => n.RetryCount).HasColumnName("retry_count");
            b.Ignore(n => n.DomainEvents);

            b.HasIndex(nameof(NotificationRequest.TenantId)).HasDatabaseName("ix_notification_requests_tenant_id");
            b.HasIndex(nameof(NotificationRequest.TenantId), nameof(NotificationRequest.CorrelationKey))
             .HasDatabaseName("ix_notification_requests_tenant_correlation");
        });
    }
}
