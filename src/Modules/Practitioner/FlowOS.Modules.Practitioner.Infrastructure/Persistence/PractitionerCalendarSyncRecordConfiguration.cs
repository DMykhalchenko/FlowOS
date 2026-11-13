// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class PractitionerCalendarSyncRecordConfiguration : IEntityTypeConfiguration<PractitionerCalendarSyncRecord>
{
    public void Configure(EntityTypeBuilder<PractitionerCalendarSyncRecord> b)
    {
        b.ToTable("practitioner_calendar_sync_records", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id");

        b.Property(x => x.TenantId)
         .HasConversion(
             id => id.HasValue ? id.Value.Value : (Guid?)null,
             raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
         .HasColumnName("tenant_id");

        b.Property(x => x.PractitionerIntegrationId)
         .HasConversion(id => id.Value, raw => PractitionerIntegrationId.From(raw))
         .HasColumnName("practitioner_integration_id");

        b.Property(x => x.SessionId).HasColumnName("session_id");
        b.Property(x => x.GoogleEventId).HasColumnName("google_event_id").HasMaxLength(512);
        b.Property(x => x.GoogleCalendarId).HasColumnName("google_calendar_id").HasMaxLength(512);
        b.Property(x => x.State).HasColumnName("state");
        b.Property(x => x.LastError).HasColumnName("last_error").HasMaxLength(1024);
        b.Property(x => x.AttemptCount).HasColumnName("attempt_count");
        b.Property(x => x.CreatedAt).HasColumnName("created_at");
        b.Property(x => x.UpdatedAt).HasColumnName("updated_at");

        // One calendar-sync record per (integration, tenant, session). The tenant is NULL for a class with no
        // studio, and a unique index treats NULLs as distinct — without NULLS NOT DISTINCT an at-least-once
        // redelivery of a studio-less event would push the class to Google twice.
        b.HasIndex(
             nameof(PractitionerCalendarSyncRecord.PractitionerIntegrationId),
             nameof(PractitionerCalendarSyncRecord.TenantId),
             nameof(PractitionerCalendarSyncRecord.SessionId))
         .IsUnique()
         .AreNullsDistinct(false)
         .HasDatabaseName("ix_practitioner_calendar_sync_records_integration_tenant_session");
    }
}
