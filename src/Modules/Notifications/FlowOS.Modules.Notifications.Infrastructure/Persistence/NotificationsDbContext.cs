// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationsDbContext : DbContext
{
    public NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : base(options) { }

    public DbSet<NotificationRequest> Notifications => Set<NotificationRequest>();
    public DbSet<ActionItem> ActionItems => Set<ActionItem>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<PlatformNotificationPreference> PlatformNotificationPreferences => Set<PlatformNotificationPreference>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<DevicePushToken> DevicePushTokens => Set<DevicePushToken>();
    public DbSet<WalletPass> WalletPasses => Set<WalletPass>();
    public DbSet<PlatformQuietHours> QuietHours => Set<PlatformQuietHours>();
    public DbSet<PlatformCountdownPreference> CountdownPreferences => Set<PlatformCountdownPreference>();
    public DbSet<PlatformDigestPreference> DigestPreferences => Set<PlatformDigestPreference>();
    public DbSet<PlatformHiddenBanner> HiddenBanners => Set<PlatformHiddenBanner>();
    public DbSet<TenantNotificationDefaults> TenantNotificationDefaults => Set<TenantNotificationDefaults>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<ActionItem>(b =>
        {
            b.ToTable("action_items", "notifications");
            b.HasKey(a => a.Id);
            b.Ignore(a => a.DomainEvents);
            b.Property(a => a.Id)
             .HasConversion(id => id.Value, raw => new ActionItemId(raw))
             .HasColumnName("id");
            b.Property(a => a.TenantId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
             .HasColumnName("tenant_id");
            b.Property(a => a.RecipientRef).HasColumnName("recipient_ref").HasMaxLength(256).IsRequired();
            b.Property(a => a.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(64);
            b.Property(a => a.SubjectKind).HasColumnName("subject_kind").HasConversion<string>().HasMaxLength(64);
            b.Property(a => a.SubjectId).HasColumnName("subject_id");
            b.Property(a => a.DeadlineUtc).HasColumnName("deadline_utc");
            b.Property(a => a.VisibleFromUtc).HasColumnName("visible_from_utc");
            b.Property(a => a.ClassStartsAtUtc).HasColumnName("class_starts_at_utc");
            b.Property(a => a.Status).HasColumnName("status");
            b.Property(a => a.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(a => a.ClosedAtUtc).HasColumnName("closed_at_utc");
            b.Property(a => a.ClosedBy).HasColumnName("closed_by").HasDefaultValue(ActionItemClosedBy.Event);

            // The tenant is NULL for a person with no studio, and a unique index treats NULLs as distinct: without
            // NULLS NOT DISTINCT an at-least-once redelivery of a studio-less event would insert a second item
            // (D24-Q15 (2)). The recipient is in the key so one event can give one item to each administrator.
            b.HasIndex(
                nameof(ActionItem.TenantId), nameof(ActionItem.RecipientRef), nameof(ActionItem.Type),
                nameof(ActionItem.SubjectKind), nameof(ActionItem.SubjectId))
             .IsUnique()
             .AreNullsDistinct(false)
             .HasDatabaseName("ux_action_items_recipient_type_subject");

            // The reads are by recipient and always for open items.
            b.HasIndex(nameof(ActionItem.RecipientRef), nameof(ActionItem.Status))
             .HasDatabaseName("ix_action_items_recipient_status");

            // The expiry sweep: open items that have a deadline.
            b.HasIndex(nameof(ActionItem.DeadlineUtc))
             .HasFilter("status = 0 AND deadline_utc IS NOT NULL")
             .HasDatabaseName("ix_action_items_open_deadline");
        });

        builder.Entity<NotificationRequest>(b =>
        {
            b.ToTable("notification_requests", "notifications");
            b.HasKey(n => n.Id);
            b.Property(n => n.Id)
             .HasConversion(id => id.Value, raw => new NotificationId(raw))
             .HasColumnName("id");
            b.Property(n => n.TenantIdOrNull)
             .HasConversion(id => id!.Value.Value, raw => new TenantId(raw))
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
            b.Property(n => n.HiddenAtUtc).HasColumnName("hidden_at_utc");
            b.Property(n => n.DiscardedAtUtc).HasColumnName("discarded_at_utc");
            b.Property(n => n.DeferUntilUtc).HasColumnName("defer_until_utc");
            b.Property(n => n.IsDigest).HasColumnName("is_digest").HasDefaultValue(false);
            // #3890 — captured at request time; nullable at storage (existing rows carry none), but the
            // entity always exposes a non-null (possibly empty) dictionary to callers.
            //
            // #3942 — the write side must never store a NULL column value. EF Core does not invoke a value
            // converter for a NULL provider value by default (only for the non-null case), so a row saved
            // with an empty dictionary — the common case — used to round-trip through NULL and come back
            // as CLR null on the next load, straight past the "always non-null" contract above. Writing
            // "{}" for an empty dictionary keeps the converter's read side (which already treats an empty
            // string as an empty dictionary) reachable on every future load; only rows written before this
            // fix — backfilled by migration 20260811193805_BackfillNullNotificationParameters — still carry
            // a literal NULL, which NotificationRequest.WithoutRecipientAddress guards separately (its own
            // second line of defence, not the only place Parameters is read — see that guard's comment).
            b.Property(n => n.Parameters)
             .HasColumnName("parameters")
             .HasColumnType("jsonb")
             .IsRequired(false)
             .HasConversion(
                 v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                 v => string.IsNullOrEmpty(v)
                     ? new Dictionary<string, string>()
                     : JsonSerializer.Deserialize<Dictionary<string, string>>(v, (JsonSerializerOptions?)null)!)
             .Metadata.SetValueComparer(new ValueComparer<IReadOnlyDictionary<string, string>>(
                 (a, b) => a!.OrderBy(x => x.Key).SequenceEqual(b!.OrderBy(x => x.Key)),
                 v => v.Aggregate(0, (hash, kv) => HashCode.Combine(hash, kv.Key, kv.Value)),
                 v => v.ToDictionary(kv => kv.Key, kv => kv.Value)));
            b.Ignore(n => n.DomainEvents);

            b.HasIndex(nameof(NotificationRequest.TenantIdOrNull)).HasDatabaseName("ix_notification_requests_tenant_id");
            b.HasIndex(nameof(NotificationRequest.TenantIdOrNull), nameof(NotificationRequest.CorrelationKey))
             .HasDatabaseName("ix_notification_requests_tenant_correlation");
            b.HasIndex(nameof(NotificationRequest.TenantIdOrNull), nameof(NotificationRequest.IsRead))
             .HasDatabaseName("ix_notification_requests_tenant_unread");
            // Duplicate-request guard, enforced at the DB level (a check-then-insert in application
            // code alone can't close the race between two concurrent requests for the same key —
            // #1966 code review). Filtered to Status = Requested (1) only, so a terminal Sent/Failed
            // row never blocks a legitimate later resend under the same correlation key.
            b.HasIndex(
                nameof(NotificationRequest.TenantIdOrNull), nameof(NotificationRequest.RecipientRef),
                nameof(NotificationRequest.CorrelationKey), nameof(NotificationRequest.Channel),
                nameof(NotificationRequest.TemplateKey))
             .IsUnique()
             .AreNullsDistinct(false)
             .HasFilter("status = 1")
             .HasDatabaseName("ux_notification_requests_pending_correlation");

            // #3679 — the same guard for the in-app channel, WITHOUT the status filter, and the difference
            // is the whole point rather than an optimisation.
            //
            // The filtered index above deliberately stops guarding once a row reaches a terminal status, so
            // a deliberate resend under the same correlation stays possible. For a DISPATCHED channel that
            // is right. For in-app it is wrong: the row IS the notification, not an attempt to deliver one,
            // so "resend" has no meaning — and since #3679 marks an in-app record Sent the moment it is
            // displayed, the filtered index would stop deduplicating it at exactly that moment.
            //
            // That is not a hypothetical regression, it is the mechanism FirstRunNudgeService currently
            // rests on. Its "exactly once, ever" needs no marker table only because a nudge sits on a
            // channel with no dispatcher and therefore never leaves Requested — the filtered index then
            // dedups it permanently as a side effect. Give that channel a dispatcher (or, here, a display
            // that marks it Sent) and every login starts creating another nudge. This index replaces that
            // accident with a rule that says what it means, and it lands in the SAME change as the status
            // transition rather than after it — between the two there would be a window with no dedup at all.
            // DO NOT DELETE THIS INDEX WITHOUT REPLACING WHAT IT DOES. It has no BEHAVIOURAL test — the
            // one that would insert twice and watch the second fail needs a real database, and
            // ScenarioWorld cannot currently migrate this context without breaking every scenario in that
            // assembly (#3692, measured). `InAppDedupIndexGuardTests` asserts only that it EXISTS with this
            // shape; that catches "someone removed it", which is the likely failure, and cannot catch a
            // subtly wrong filter. The behavioural test is tracked and blocked on #3692.
            b.HasIndex(
                nameof(NotificationRequest.TenantIdOrNull), nameof(NotificationRequest.RecipientRef),
                nameof(NotificationRequest.CorrelationKey), nameof(NotificationRequest.TemplateKey))
             .IsUnique()
             .AreNullsDistinct(false)
             .HasFilter($"channel = {(int)NotificationChannel.InApp}")
             .HasDatabaseName("ux_notification_requests_inapp_correlation");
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

        // #7454 — a person's Web-Push subscription per device. IPlatformOwned: keyed by the person, no tenant. The endpoint is the device's
        // identity and is unique, so a re-subscribe upserts one row rather than growing a second.
        builder.Entity<PushSubscription>(b =>
        {
            b.ToTable("push_subscriptions", "notifications");
            b.HasKey(s => s.Id);
            b.Property(s => s.Id)
             .HasConversion(id => id.Value, raw => new PushSubscriptionId(raw))
             .HasColumnName("id");
            b.Property(s => s.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(s => s.Endpoint).HasColumnName("endpoint").HasMaxLength(PushSubscription.EndpointMaxLength);
            b.Property(s => s.P256dh).HasColumnName("p256dh").HasMaxLength(PushSubscription.KeyMaxLength);
            b.Property(s => s.Auth).HasColumnName("auth").HasMaxLength(PushSubscription.KeyMaxLength);
            b.Property(s => s.Device).HasColumnName("device").HasMaxLength(PushSubscription.DeviceMaxLength);
            b.Property(s => s.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(s => s.LastSeenAtUtc).HasColumnName("last_seen_at_utc");
            b.Ignore(s => s.DomainEvents);

            b.HasIndex(nameof(PushSubscription.Endpoint)).IsUnique().HasDatabaseName("ix_push_subscriptions_endpoint");
            b.HasIndex(nameof(PushSubscription.ActorId)).HasDatabaseName("ix_push_subscriptions_actor");
        });

        // net11 3.7 (#11872) — the push token of a native-shell device, one per device session. IPlatformOwned: the person, no tenant. The session id is unique, so
        // a token the system rotated is an upsert and never a second row.
        builder.Entity<DevicePushToken>(b =>
        {
            b.ToTable("device_push_tokens", "notifications");
            b.HasKey(t => t.Id);
            b.Property(t => t.Id)
             .HasConversion(id => id.Value, raw => new DevicePushTokenId(raw))
             .HasColumnName("id");
            b.Property(t => t.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(t => t.DeviceSessionId).HasColumnName("device_session_id");
            b.Property(t => t.Provider).HasConversion<string>().HasColumnName("provider").HasMaxLength(16);
            b.Property(t => t.Token).HasColumnName("token").HasMaxLength(DevicePushToken.TokenMaxLength);
            b.Property(t => t.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(t => t.UpdatedAtUtc).HasColumnName("updated_at_utc");
            b.Ignore(t => t.DomainEvents);

            b.HasIndex(nameof(DevicePushToken.DeviceSessionId)).IsUnique().HasDatabaseName("ix_device_push_tokens_session");
            b.HasIndex(nameof(DevicePushToken.ActorId)).HasDatabaseName("ix_device_push_tokens_actor");
        });

        // #10876 — the Wallet pass of a booking and the devices that follow it. Platform store, no tenant and no actor (IPlatformGlobal).
        builder.Entity<WalletPass>(b =>
        {
            b.ToTable("wallet_passes", "notifications");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new WalletPassId(raw))
             .HasColumnName("id");
            b.Property(p => p.BookingRef).HasColumnName("booking_ref");
            b.Property(p => p.Serial).HasColumnName("serial").HasMaxLength(WalletPass.SerialMaxLength);
            b.Property(p => p.AuthToken).HasColumnName("auth_token").HasMaxLength(WalletPass.AuthTokenMaxLength);
            b.Property(p => p.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(p => p.ChangedAtUtc).HasColumnName("changed_at_utc");
            b.HasIndex(p => p.BookingRef).IsUnique().HasDatabaseName("ux_wallet_passes_booking");
            b.HasIndex(p => p.Serial).IsUnique().HasDatabaseName("ux_wallet_passes_serial");
            // ADR-0029: events mark a pass changed while a device registers on it.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            b.OwnsMany(p => p.Devices, d =>
            {
                d.ToTable("wallet_pass_devices", "notifications");
                d.WithOwner().HasForeignKey("pass_id");
                d.Property<WalletPassId>("pass_id").HasConversion(id => id.Value, raw => new WalletPassId(raw));
                d.HasKey("pass_id", nameof(WalletPassDevice.DeviceLibraryId));
                d.Property(x => x.DeviceLibraryId).HasColumnName("device_library_id").HasMaxLength(WalletPass.DeviceFieldMaxLength);
                d.Property(x => x.PushToken).HasColumnName("push_token").HasMaxLength(WalletPass.DeviceFieldMaxLength);
                d.Property(x => x.RegisteredAtUtc).HasColumnName("registered_at_utc");
            });
            b.Navigation(p => p.Devices).UsePropertyAccessMode(PropertyAccessMode.Field);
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
            // DEC-267 — a flags number (QuietHoursPassThrough, append-only); 0 = nothing passes.
            b.Property(q => q.PassThrough).HasColumnName("pass_through").HasDefaultValue(QuietHoursPassThrough.None);
            b.Ignore(q => q.DomainEvents);
        });

        // #7371 — a person's countdown threshold. Tenant-agnostic (IPlatformOwned), keyed by the actor; the number is the lead in minutes.
        builder.Entity<PlatformCountdownPreference>(b =>
        {
            b.ToTable("platform_countdown_preferences", "notifications");
            b.HasKey(p => p.ActorId);
            b.Property(p => p.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(p => p.Threshold).HasColumnName("threshold_minutes");
            b.Ignore(p => p.DomainEvents);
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

        // #7477 — the banners a person closed in «Актуальне»: per class, an alarm per episode. Platform-owned, keyed by actor + banner.
        builder.Entity<PlatformHiddenBanner>(b =>
        {
            b.ToTable("platform_hidden_banners", "notifications");
            b.HasKey(x => new { x.ActorId, x.Kind, x.SlotId, x.EpisodeTicks });
            b.Property(x => x.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(x => x.Kind).HasColumnName("kind");
            b.Property(x => x.SlotId).HasColumnName("slot_id");
            b.Property(x => x.EpisodeTicks).HasColumnName("episode_ticks");
            b.Property(x => x.HiddenAtUtc).HasColumnName("hidden_at_utc");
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
