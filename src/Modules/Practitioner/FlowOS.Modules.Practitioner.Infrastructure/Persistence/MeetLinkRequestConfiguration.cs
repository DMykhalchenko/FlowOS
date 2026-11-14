// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class MeetLinkRequestConfiguration : IEntityTypeConfiguration<MeetLinkRequest>
{
    public void Configure(EntityTypeBuilder<MeetLinkRequest> b)
    {
        b.ToTable("meet_link_requests", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id");

        b.Property(x => x.TenantId)
         .HasConversion(
             id => id.HasValue ? id.Value.Value : (Guid?)null,
             raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
         .HasColumnName("tenant_id");

        b.Property(x => x.SessionId).HasColumnName("session_id");

        b.Property(x => x.PractitionerActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("practitioner_actor_id");

        // Stored as the ordinal; MeetLinkRequestState is append-only with its numbers written out.
        b.Property(x => x.State).HasColumnName("state");
        b.Property(x => x.LastError).HasColumnName("last_error").HasMaxLength(1024);
        b.Property(x => x.AttemptCount).HasColumnName("attempt_count");
        b.Property(x => x.CreatedAt).HasColumnName("created_at");
        b.Property(x => x.UpdatedAt).HasColumnName("updated_at");

        // One wish per class. The tenant is NULL for a class with no studio, and a unique index treats NULLs as distinct — without
        // NULLS NOT DISTINCT a double submit of a studio-less class would make two requests.
        b.HasIndex(nameof(MeetLinkRequest.TenantId), nameof(MeetLinkRequest.SessionId))
         .IsUnique()
         .AreNullsDistinct(false)
         .HasDatabaseName("ix_meet_link_requests_tenant_session");

        b.HasIndex(nameof(MeetLinkRequest.State)).HasDatabaseName("ix_meet_link_requests_state");
    }
}
