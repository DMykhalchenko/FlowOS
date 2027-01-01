// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.ValueObjects;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Modules.Integrations.Infrastructure.OAuth;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence;

public sealed class IntegrationsDbContext : DbContext
{
    public IntegrationsDbContext(DbContextOptions<IntegrationsDbContext> options) : base(options) { }

    public DbSet<TenantIntegration> TenantIntegrations => Set<TenantIntegration>();
    public DbSet<ExternalAccount> ExternalAccounts => Set<ExternalAccount>();
    public DbSet<IntegrationEventLog> IntegrationEventLogs => Set<IntegrationEventLog>();
    public DbSet<TenantFeedToken> TenantFeedTokens => Set<TenantFeedToken>();
    public DbSet<TenantCalendarSyncRecord> TenantCalendarSyncRecords => Set<TenantCalendarSyncRecord>();
    public DbSet<OAuthStateRecord> OAuthStates => Set<OAuthStateRecord>();
    public DbSet<ZoomConnection> ZoomConnections => Set<ZoomConnection>();
    public DbSet<ZoomMeetingRequest> ZoomMeetingRequests => Set<ZoomMeetingRequest>();
    public DbSet<ZoomParticipantEvent> ZoomParticipantEvents => Set<ZoomParticipantEvent>();
    public DbSet<RegionAlarmState> RegionAlarmStates => Set<RegionAlarmState>();
    public DbSet<AlarmSignalInboxEntry> AlarmSignalInbox => Set<AlarmSignalInboxEntry>();
    public DbSet<SpaceAlarmSource> SpaceAlarmSources => Set<SpaceAlarmSource>();
    public DbSet<SpaceAdsConversionConnection> SpaceAdsConversionConnections => Set<SpaceAdsConversionConnection>();
    public DbSet<TeacherAdsConversionConnection> TeacherAdsConversionConnections => Set<TeacherAdsConversionConnection>();
    public DbSet<SpaceAdClickPermission> SpaceAdClickPermissions => Set<SpaceAdClickPermission>();
    public DbSet<TeacherAdClickPermission> TeacherAdClickPermissions => Set<TeacherAdClickPermission>();
    public DbSet<SpacePendingAdsConversion> SpacePendingAdsConversions => Set<SpacePendingAdsConversion>();
    public DbSet<TeacherPendingAdsConversion> TeacherPendingAdsConversions => Set<TeacherPendingAdsConversion>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<RegionAlarmState>(b =>
        {
            b.ToTable("region_alarm_states", "integrations");
            b.HasKey(e => new { e.Provider, e.RegionId });
            b.Property(e => e.Provider).HasColumnName("provider").HasMaxLength(64);
            b.Property(e => e.RegionId).HasColumnName("region_id").HasMaxLength(64);
            // By ordinal: Level is append-only (None = 0, Yellow = 1, Red = 2).
            b.Property(e => e.Level).HasColumnName("level");
            b.Property(e => e.ObservedAtUtc).HasColumnName("observed_at_utc");
            b.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc");
            b.Property(e => e.ActorName).HasColumnName("actor_name").HasMaxLength(RegionAlarmState.MaxActorNameLength);
            // Two instances reading the same provider can both see «Red → None»; the second to write loses (ADR-0029) and the next poll reconciles.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(e => e.DomainEvents);
        });

        builder.Entity<SpaceAlarmSource>(b =>
        {
            b.ToTable("space_alarm_sources", "integrations");
            b.HasKey(e => e.TenantId);
            b.Property(e => e.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            // By ordinal: SpaceAlarmSourceMode is append-only (Map = 0, Manual = 1).
            b.Property(e => e.Mode).HasColumnName("mode");
            b.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(e => e.DomainEvents);
        });

        builder.Entity<AlarmSignalInboxEntry>(b =>
        {
            b.ToTable("alarm_signal_inbox", "integrations");
            b.HasKey(e => e.SourceEventId);
            b.Property(e => e.SourceEventId).HasColumnName("source_event_id").HasMaxLength(64);
            b.Property(e => e.ReceivedAtUtc).HasColumnName("received_at_utc");
        });

        builder.Entity<ExternalAccount>(b =>
        {
            b.ToTable("external_accounts", "integrations");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id)
             .HasConversion(id => id.Value, raw => new ExternalAccountId(raw))
             .HasColumnName("id");
            b.Property(e => e.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(e => e.Provider).HasColumnName("provider");
            b.Property(e => e.Capability).HasColumnName("capability");
            b.Property(e => e.ExternalAccountReference).HasColumnName("external_account_reference");
            b.Property(e => e.AccessTokenRef).HasColumnName("access_token_ref");
            b.Property(e => e.RefreshTokenRef).HasColumnName("refresh_token_ref");
            b.Property(e => e.AccessTokenExpiresAt).HasColumnName("access_token_expires_at");
            b.Property(e => e.IsConnected).HasColumnName("is_connected");
            b.Property(e => e.CredentialVersion).HasColumnName("credential_version");
            b.Property(e => e.ConnectedByUserId).HasColumnName("connected_by_user_id");
            b.Property(e => e.ConnectedAt).HasColumnName("connected_at");
            b.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            b.Property(e => e.RevokedAt).HasColumnName("revoked_at");
            b.Property(e => e.UsesAppCalendar).HasColumnName("uses_app_calendar").HasDefaultValue(false);
            b.Property(e => e.FlowOsCalendarId).HasColumnName("flowos_calendar_id").HasMaxLength(512);
            b.Ignore(e => e.DomainEvents);
            b.HasIndex(nameof(ExternalAccount.TenantId)).HasDatabaseName("ix_external_accounts_tenant_id");
        });

        builder.Entity<TenantIntegration>(b =>
        {
            b.ToTable("tenant_integrations", "integrations");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id)
             .HasConversion(id => id.Value, raw => new TenantIntegrationId(raw))
             .HasColumnName("id");
            b.Property(e => e.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(e => e.Provider).HasColumnName("provider");
            b.Property(e => e.Capability).HasColumnName("capability");
            b.Property(e => e.Status).HasColumnName("status");
            b.Property(e => e.IsEnabled).HasColumnName("is_enabled");
            b.Property(e => e.LastSyncAt).HasColumnName("last_sync_at");
            b.Property(e => e.LastError).HasColumnName("last_error");
            b.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");
            b.Property(e => e.CreatedAt).HasColumnName("created_at");
            b.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            b.HasIndex(nameof(TenantIntegration.TenantId)).HasDatabaseName("ix_tenant_integrations_tenant_id");
            b.HasIndex(
                nameof(TenantIntegration.TenantId),
                nameof(TenantIntegration.Provider),
                nameof(TenantIntegration.Capability))
             .IsUnique()
             .HasDatabaseName("uq_tenant_integrations_tenant_provider_capability");

            b.Ignore(e => e.DomainEvents);
        });

        builder.Entity<IntegrationEventLog>(b =>
        {
            b.ToTable("integration_event_log", "integrations");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).HasColumnName("id");
            b.Property(e => e.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(e => e.Provider).HasColumnName("provider");
            b.Property(e => e.Capability).HasColumnName("capability");
            b.Property(e => e.EventType).HasColumnName("event_type").HasMaxLength(64);
            b.Property(e => e.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(256);
            b.Property(e => e.ErrorCode).HasColumnName("error_code").HasMaxLength(128);
            b.Property(e => e.Detail).HasColumnName("detail").HasMaxLength(1024);
            b.Property(e => e.OccurredAt).HasColumnName("occurred_at");
            b.HasIndex(nameof(IntegrationEventLog.TenantId)).HasDatabaseName("ix_integration_event_log_tenant_id");
            b.HasIndex(nameof(IntegrationEventLog.IdempotencyKey)).HasDatabaseName("ix_integration_event_log_idempotency_key");
        });

        builder.Entity<TenantFeedToken>(b =>
        {
            b.ToTable("tenant_feed_tokens", "integrations");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id)
             .HasConversion(id => id.Value, raw => new TenantFeedTokenId(raw))
             .HasColumnName("id");
            b.Property(e => e.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(e => e.Kind)
             .HasConversion<string>()
             .HasColumnName("kind");
            b.Property(e => e.TokenValue)
             .HasConversion(v => v.Value, raw => FeedTokenValue.From(raw))
             .HasColumnName("token_value");
            b.Property(e => e.IssuedAt).HasColumnName("issued_at");
            b.Property(e => e.RotatedAt).HasColumnName("rotated_at");
            b.Property(e => e.DisabledAt).HasColumnName("disabled_at");

            // INV-INT-007 — token opacity is a domain-level invariant (FeedTokenValue.From); this index
            // makes it a storage-level guarantee too: no two rows, active or disabled, share a value.
            b.HasIndex(e => e.TokenValue).IsUnique().HasDatabaseName("ix_tenant_feed_tokens_token_value");

            // One row per (tenant, kind) — Issue/Reactivate never create a second row for the same feed.
            b.HasIndex(nameof(TenantFeedToken.TenantId), nameof(TenantFeedToken.Kind))
             .IsUnique()
             .HasDatabaseName("ix_tenant_feed_tokens_tenant_id_kind");

            b.Ignore(e => e.DomainEvents);
        });

        builder.Entity<TenantCalendarSyncRecord>(b =>
        {
            b.ToTable("tenant_calendar_sync_records", "integrations");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).HasColumnName("id");
            b.Property(e => e.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(e => e.TenantIntegrationId)
             .HasConversion(id => id.Value, raw => new TenantIntegrationId(raw))
             .HasColumnName("tenant_integration_id");
            b.Property(e => e.SessionId).HasColumnName("session_id");
            b.Property(e => e.GoogleEventId).HasColumnName("google_event_id").HasMaxLength(512);
            b.Property(e => e.GoogleCalendarId).HasColumnName("google_calendar_id").HasMaxLength(512);
            b.Property(e => e.State).HasColumnName("state");
            b.Property(e => e.LastError).HasColumnName("last_error").HasMaxLength(1024);
            b.Property(e => e.AttemptCount).HasColumnName("attempt_count");
            b.Property(e => e.CreatedAt).HasColumnName("created_at");
            b.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            // #4439 — retry sweep support.
            b.Property(e => e.PendingTitle).HasColumnName("pending_title").HasMaxLength(512);
            b.Property(e => e.PendingStartUtc).HasColumnName("pending_start_utc");
            b.Property(e => e.PendingEndUtc).HasColumnName("pending_end_utc");
            b.Property(e => e.PendingLocation).HasColumnName("pending_location").HasMaxLength(512);
            b.Property(e => e.NextRetryAtUtc).HasColumnName("next_retry_at_utc");

            b.HasIndex(nameof(TenantCalendarSyncRecord.State), nameof(TenantCalendarSyncRecord.NextRetryAtUtc))
             .HasDatabaseName("ix_tenant_calendar_sync_records_state_next_retry_at_utc");

            // One calendar-sync record per (tenant, session) — the issue's own stated constraint.
            b.HasIndex(nameof(TenantCalendarSyncRecord.TenantId), nameof(TenantCalendarSyncRecord.SessionId))
             .IsUnique()
             .HasDatabaseName("ix_tenant_calendar_sync_records_tenant_id_session_id");

            b.HasIndex(nameof(TenantCalendarSyncRecord.TenantIntegrationId))
             .HasDatabaseName("ix_tenant_calendar_sync_records_tenant_integration_id");
        });

        builder.Entity<OAuthStateRecord>(b =>
        {
            b.ToTable("oauth_states", "integrations");
            b.HasKey(e => e.Value);
            b.Property(e => e.Value).HasColumnName("value").HasMaxLength(64);
            b.Property(e => e.ExpiresAt).HasColumnName("expires_at");
        });

        // Platform-scoped (IPlatformOwned): a person's own Zoom, no TenantId (DEC-364, DEC-410).
        builder.Entity<SpaceAdsConversionConnection>(b =>
        {
            b.ToTable("space_ads_conversion_connections", "integrations");
            // One row per owner.
            b.HasKey(e => e.TenantId);
            b.Property(e => e.TenantId).HasConversion(id => id.Value, raw => new TenantId(raw)).HasColumnName("tenant_id");
            b.Property(e => e.DatasetId).HasColumnName("dataset_id").HasMaxLength(MetaDatasetId.MaxLength);
            b.Property(e => e.AccessTokenRef).HasColumnName("access_token_ref");
            b.Property(e => e.TermsVersion).HasColumnName("terms_version");
            b.Property(e => e.TermsAcceptedAt).HasColumnName("terms_accepted_at");
            b.Property(e => e.TermsAcceptedByUserId).HasColumnName("terms_accepted_by_user_id");
            b.Property(e => e.LastEventAt).HasColumnName("last_event_at");
            b.Property(e => e.CreatedAt).HasColumnName("created_at");
            b.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(e => e.DomainEvents);
            b.Ignore(e => e.IsConnected);
        });

        builder.Entity<TeacherAdsConversionConnection>(b =>
        {
            b.ToTable("teacher_ads_conversion_connections", "integrations");
            // One row per owner.
            b.HasKey(e => e.ActorId);
            b.Property(e => e.ActorId).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("actor_id");
            b.Property(e => e.DatasetId).HasColumnName("dataset_id").HasMaxLength(MetaDatasetId.MaxLength);
            b.Property(e => e.AccessTokenRef).HasColumnName("access_token_ref");
            b.Property(e => e.TermsVersion).HasColumnName("terms_version");
            b.Property(e => e.TermsAcceptedAt).HasColumnName("terms_accepted_at");
            b.Property(e => e.TermsAcceptedByUserId).HasColumnName("terms_accepted_by_user_id");
            b.Property(e => e.LastEventAt).HasColumnName("last_event_at");
            b.Property(e => e.CreatedAt).HasColumnName("created_at");
            b.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(e => e.DomainEvents);
            b.Ignore(e => e.IsConnected);
        });

        // #13976 — a visitor's permission with the ad click mark, erased after seven days.
        builder.Entity<SpaceAdClickPermission>(b =>
        {
            b.ToTable("space_ad_click_permissions", "integrations");
            b.HasKey(e => new { e.TenantId, e.VisitorKey });
            b.Property(e => e.TenantId).HasConversion(id => id.Value, raw => new TenantId(raw)).HasColumnName("tenant_id");
            b.Property(e => e.VisitorKey).HasColumnName("visitor_key");
            b.Property(e => e.ClickMark).HasColumnName("click_mark").HasMaxLength(MetaClickMark.MaxLength);
            b.Property(e => e.UserAgent).HasColumnName("user_agent").HasMaxLength(AdClickPermission.UserAgentMaxLength);
            b.Property(e => e.GivenAt).HasColumnName("given_at");
            b.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            b.HasIndex(e => e.ExpiresAt);
        });

        builder.Entity<TeacherAdClickPermission>(b =>
        {
            b.ToTable("teacher_ad_click_permissions", "integrations");
            b.HasKey(e => new { e.ActorId, e.VisitorKey });
            b.Property(e => e.ActorId).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("actor_id");
            b.Property(e => e.VisitorKey).HasColumnName("visitor_key");
            b.Property(e => e.ClickMark).HasColumnName("click_mark").HasMaxLength(MetaClickMark.MaxLength);
            b.Property(e => e.UserAgent).HasColumnName("user_agent").HasMaxLength(AdClickPermission.UserAgentMaxLength);
            b.Property(e => e.GivenAt).HasColumnName("given_at");
            b.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            b.HasIndex(e => e.ExpiresAt);
        });

        builder.Entity<SpacePendingAdsConversion>(b =>
        {
            b.ToTable("space_pending_ads_conversions", "integrations");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
            b.Property(e => e.TenantId).HasConversion(id => id.Value, raw => new TenantId(raw)).HasColumnName("tenant_id");
            b.Property(e => e.VisitorKey).HasColumnName("visitor_key");
            b.Property(e => e.Kind).HasConversion<string>().HasMaxLength(32).HasColumnName("kind");
            b.Property(e => e.SubjectId).HasColumnName("subject_id");
            b.Property(e => e.RecordedAt).HasColumnName("recorded_at");
            b.HasIndex(e => new { e.TenantId, e.Kind, e.SubjectId }).IsUnique();
            b.HasIndex(e => new { e.TenantId, e.VisitorKey });
        });

        builder.Entity<TeacherPendingAdsConversion>(b =>
        {
            b.ToTable("teacher_pending_ads_conversions", "integrations");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
            b.Property(e => e.ActorId).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("actor_id");
            b.Property(e => e.VisitorKey).HasColumnName("visitor_key");
            b.Property(e => e.Kind).HasConversion<string>().HasMaxLength(32).HasColumnName("kind");
            b.Property(e => e.SubjectId).HasColumnName("subject_id");
            b.Property(e => e.RecordedAt).HasColumnName("recorded_at");
            b.HasIndex(e => new { e.ActorId, e.Kind, e.SubjectId }).IsUnique();
            b.HasIndex(e => new { e.ActorId, e.VisitorKey });
        });

        builder.Entity<ZoomConnection>(b =>
        {
            b.ToTable("zoom_connections", "integrations");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).HasConversion(id => id.Value, raw => new ZoomConnectionId(raw)).HasColumnName("id");
            b.Property(e => e.ActorId).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("actor_id");
            b.Property(e => e.Status).HasConversion<string>().HasMaxLength(16).HasColumnName("status");
            b.Property(e => e.ZoomUserId).HasColumnName("zoom_user_id").HasMaxLength(64);
            b.Property(e => e.Plan).HasConversion<string>().HasMaxLength(16).HasColumnName("plan");
            b.Property(e => e.AccessTokenRef).HasColumnName("access_token_ref");
            b.Property(e => e.RefreshTokenRef).HasColumnName("refresh_token_ref");
            b.Property(e => e.AccessTokenExpiresAt).HasColumnName("access_token_expires_at");
            b.Property(e => e.CreatedAt).HasColumnName("created_at");
            b.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(e => e.DomainEvents);
            b.Ignore(e => e.IsConnected);

            // One Zoom connection per person.
            b.HasIndex(e => e.ActorId).IsUnique().HasDatabaseName("uq_zoom_connections_actor_id");
        });

        builder.Entity<ZoomMeetingRequest>(b =>
        {
            b.ToTable("zoom_meeting_requests", "integrations");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).HasConversion(id => id.Value, raw => new ZoomMeetingRequestId(raw)).HasColumnName("id");
            b.Property(e => e.ActorId).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("actor_id");
            b.Property(e => e.PendingSlotId).HasColumnName("pending_slot_id");
            b.Property(e => e.Token).HasColumnName("token").HasMaxLength(12);
            b.Property(e => e.Status).HasConversion<string>().HasMaxLength(16).HasColumnName("status");
            b.Property(e => e.MeetingId).HasColumnName("meeting_id");
            b.Property(e => e.JoinUrl).HasColumnName("join_url").HasMaxLength(1024);
            b.Property(e => e.FailureCode).HasColumnName("failure_code").HasMaxLength(64);
            b.Property(e => e.CreatedAt).HasColumnName("created_at");
            b.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(e => e.AgendaToken);

            // DEC-410 item 2: the idempotency key. A second insert of one (person, PendingSlotId) fails here, before it can reach Zoom.
            b.HasIndex(e => new { e.ActorId, e.PendingSlotId }).IsUnique().HasDatabaseName("uq_zoom_meeting_requests_actor_slot");
        });

        // Z3 (#10375, DEC-411): the participant events of a host's Zoom meetings; platform-scoped, immutable, no name / e-mail / phone.
        builder.Entity<ZoomParticipantEvent>(b =>
        {
            b.ToTable("zoom_participant_events", "integrations");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).HasConversion(id => id.Value, raw => new ZoomParticipantEventId(raw)).HasColumnName("id");
            b.Property(e => e.ActorId).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("actor_id");
            b.Property(e => e.EventKey).HasColumnName("event_key").HasMaxLength(64);
            b.Property(e => e.MeetingId).HasColumnName("meeting_id");
            b.Property(e => e.MeetingUuid).HasColumnName("meeting_uuid").HasMaxLength(128);
            b.Property(e => e.Kind).HasConversion<string>().HasMaxLength(16).HasColumnName("kind");
            b.Property(e => e.ParticipantUuid).HasColumnName("participant_uuid").HasMaxLength(128);
            b.Property(e => e.RegistrantId).HasColumnName("registrant_id").HasMaxLength(128);
            b.Property(e => e.OccurredAt).HasColumnName("occurred_at");
            b.Property(e => e.ReceivedAt).HasColumnName("received_at");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            // A delivery Zoom repeats is stored once: the key is the idempotency of the endpoint.
            b.HasIndex(e => e.EventKey).IsUnique().HasDatabaseName("uq_zoom_participant_events_event_key");
            b.HasIndex(e => e.MeetingId).HasDatabaseName("ix_zoom_participant_events_meeting_id");
            b.HasIndex(e => e.ActorId).HasDatabaseName("ix_zoom_participant_events_actor_id");
        });
    }
}
