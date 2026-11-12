// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class PractitionerIntegrationConfiguration : IEntityTypeConfiguration<PractitionerIntegration>
{
    public void Configure(EntityTypeBuilder<PractitionerIntegration> b)
    {
        b.ToTable("practitioner_integrations", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id)
         .HasConversion(id => id.Value, raw => PractitionerIntegrationId.From(raw))
         .HasColumnName("id");

        // IPlatformOwned — the connection follows the person across every studio; no TenantId column.
        b.Property(x => x.ActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("actor_id");

        b.Property(x => x.Provider).HasColumnName("provider");
        b.Property(x => x.Status).HasColumnName("status");
        b.Property(x => x.DegradeReason).HasColumnName("degrade_reason");
        b.Property(x => x.UsesAppCalendar).HasColumnName("uses_app_calendar").HasDefaultValue(false);
        b.Property(x => x.FlowOsCalendarId).HasColumnName("flowos_calendar_id").HasMaxLength(512);

        b.Property(x => x.Credential)
         .HasConversion(
             credential => credential.HasValue ? credential.Value.EncryptedValue : null,
             raw => string.IsNullOrWhiteSpace(raw) ? null : (OAuthCredential?)OAuthCredential.From(raw))
         .HasColumnName("credential_encrypted");

        b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
        b.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc");

        // Cross-studio single-record invariant (integration-ownership-blueprint.md): one connection per
        // provider per practitioner, regardless of how many active StudioCollaborations they have.
        b.HasIndex(x => new { x.ActorId, x.Provider })
         .IsUnique()
         .HasDatabaseName("ix_practitioner_integrations_actor_id_provider");

        b.Ignore(x => x.DomainEvents);
    }
}
