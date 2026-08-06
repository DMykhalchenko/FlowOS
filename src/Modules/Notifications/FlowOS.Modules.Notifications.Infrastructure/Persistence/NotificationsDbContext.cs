using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationsDbContext : DbContext
{
    public NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : base(options) { }

    public DbSet<NotificationRequest> Notifications => Set<NotificationRequest>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<PlatformNotificationPreference> PlatformNotificationPreferences => Set<PlatformNotificationPreference>();
    public DbSet<PlatformQuietHours> QuietHours => Set<PlatformQuietHours>();
    public DbSet<PlatformDigestPreference> DigestPreferences => Set<PlatformDigestPreference>();
    public DbSet<TenantNotificationDefaults> TenantNotificationDefaults => Set<TenantNotificationDefaults>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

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
            // #3672 — defaults false, which reads correctly for every row written before this shipped: those
            // rows carry no answer, and "no further attempt is scheduled" is the truthful reading of a
            // notification whose dispatcher stopped touching it long ago.
            b.Property(n => n.WillRetry).HasColumnName("will_retry").HasDefaultValue(false);
            b.Property(n => n.IsRead).HasColumnName("is_read").HasDefaultValue(false);
            b.Property(n => n.ReadAtUtc).HasColumnName("read_at_utc");
            b.Property(n => n.DeferUntilUtc).HasColumnName("defer_until_utc");
            b.Property(n => n.IsDigest).HasColumnName("is_digest").HasDefaultValue(false);
            b.Ignore(n => n.DomainEvents);

            b.HasIndex(nameof(NotificationRequest.TenantId)).HasDatabaseName("ix_notification_requests_tenant_id");
            b.HasIndex(nameof(NotificationRequest.TenantId), nameof(NotificationRequest.CorrelationKey))
             .HasDatabaseName("ix_notification_requests_tenant_correlation");
            b.HasIndex(nameof(NotificationRequest.TenantId), nameof(NotificationRequest.IsRead))
             .HasDatabaseName("ix_notification_requests_tenant_unread");
            // Duplicate-request guard, enforced at the DB level (a check-then-insert in application
            // code alone can't close the race between two concurrent requests for the same key —
            // #1966 code review). Filtered to Status = Requested (1) only, so a terminal Sent/Failed
            // row never blocks a legitimate later resend under the same correlation key.
            b.HasIndex(
                nameof(NotificationRequest.TenantId), nameof(NotificationRequest.RecipientRef),
                nameof(NotificationRequest.CorrelationKey), nameof(NotificationRequest.Channel),
                nameof(NotificationRequest.TemplateKey))
             .IsUnique()
             .HasFilter("status = 1")
             .HasDatabaseName("ux_notification_requests_pending_correlation");
        });

        builder.Entity<NotificationPreference>(b =>
        {
            b.ToTable("notification_preferences", "notifications");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new NotificationPreferenceId(raw))
             .HasColumnName("id");
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(p => p.RecipientId).HasColumnName("recipient_id").HasMaxLength(256);
            b.Property(p => p.NotificationType).HasColumnName("notification_type").HasMaxLength(128);
            b.Property(p => p.Channel).HasColumnName("channel");
            b.Property(p => p.IsEnabled).HasColumnName("is_enabled");
            b.Ignore(p => p.DomainEvents);

            b.HasIndex(
                nameof(NotificationPreference.TenantId),
                nameof(NotificationPreference.RecipientId),
                nameof(NotificationPreference.NotificationType),
                nameof(NotificationPreference.Channel))
             .IsUnique()
             .HasDatabaseName("ix_notification_preferences_unique");
        });

        // #2678 — the same preference, for a notification addressed to a PERSON. No tenant_id column:
        // IPlatformOwned forbids it, and the whole point is that there is no studio to key this under.
        builder.Entity<PlatformNotificationPreference>(b =>
        {
            b.ToTable("platform_notification_preferences", "notifications");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new NotificationPreferenceId(raw))
             .HasColumnName("id");
            b.Property(p => p.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(p => p.NotificationType).HasColumnName("notification_type").HasMaxLength(128);
            b.Property(p => p.Channel).HasColumnName("channel");
            b.Property(p => p.IsEnabled).HasColumnName("is_enabled");
            b.Ignore(p => p.DomainEvents);

            b.HasIndex(
                nameof(PlatformNotificationPreference.ActorId),
                nameof(PlatformNotificationPreference.NotificationType),
                nameof(PlatformNotificationPreference.Channel))
             .IsUnique()
             .HasDatabaseName("ix_platform_notification_preferences_unique");
        });

        // #2861 — a person's quiet-hours window. Tenant-agnostic (IPlatformOwned), keyed by the actor: one
        // window per person, so ActorId IS the key. Times stored as `time`, timezone as a validated IANA id.
        builder.Entity<PlatformQuietHours>(b =>
        {
            b.ToTable("platform_quiet_hours", "notifications");
            b.HasKey(q => q.ActorId);
            b.Property(q => q.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(q => q.IsEnabled).HasColumnName("is_enabled");
            b.Property(q => q.Start).HasColumnName("start_local");
            b.Property(q => q.End).HasColumnName("end_local");
            b.Property(q => q.TimeZoneId).HasColumnName("time_zone_id").HasMaxLength(64).HasDefaultValue("UTC");
            b.Ignore(q => q.DomainEvents);
        });

        // #2862 — a person's digest cadence. Tenant-agnostic (IPlatformOwned), keyed by the actor.
        builder.Entity<PlatformDigestPreference>(b =>
        {
            b.ToTable("platform_digest_preferences", "notifications");
            b.HasKey(p => p.ActorId);
            b.Property(p => p.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(p => p.Cadence).HasColumnName("cadence");
            b.Ignore(p => p.DomainEvents);
        });

        // #2863 — a studio's tenant-level notification defaults. Tenant-scoped (ITenantOwned), keyed by the
        // TenantId: exactly one defaults row per tenant, so TenantId IS the key.
        builder.Entity<TenantNotificationDefaults>(b =>
        {
            b.ToTable("tenant_notification_defaults", "notifications");
            b.HasKey(d => d.TenantId);
            b.Property(d => d.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(d => d.OperationalEnabled).HasColumnName("operational_enabled").HasDefaultValue(true);
            // #2895 — the per-channel default axis. Both default true (every channel on) so existing rows
            // written before this column keep the prior behaviour.
            b.Property(d => d.EmailEnabledByDefault).HasColumnName("email_enabled_by_default").HasDefaultValue(true);
            b.Property(d => d.TelegramEnabledByDefault).HasColumnName("telegram_enabled_by_default").HasDefaultValue(true);
            // #2896 — the tenant's default quiet-hours window (off by default; parts stored even while off).
            b.Property(d => d.QuietHoursEnabled).HasColumnName("quiet_hours_enabled").HasDefaultValue(false);
            b.Property(d => d.QuietHoursStart).HasColumnName("quiet_hours_start").HasDefaultValue(new TimeOnly(22, 0));
            b.Property(d => d.QuietHoursEnd).HasColumnName("quiet_hours_end").HasDefaultValue(new TimeOnly(7, 0));
            b.Property(d => d.QuietHoursTimeZoneId).HasColumnName("quiet_hours_time_zone_id").HasDefaultValue("UTC");
            b.Ignore(d => d.DomainEvents);
        });
    }
}
