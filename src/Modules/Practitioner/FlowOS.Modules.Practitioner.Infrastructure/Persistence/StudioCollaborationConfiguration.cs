// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class StudioCollaborationConfiguration : IEntityTypeConfiguration<StudioCollaboration>
{
    public void Configure(EntityTypeBuilder<StudioCollaboration> b)
    {
        b.ToTable("studio_collaborations", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id)
         .HasConversion(id => id.Value, raw => CollaborationId.From(raw))
         .HasColumnName("id");

        b.Property(x => x.TenantId)
         .HasConversion(id => id.Value, raw => new TenantId(raw))
         .HasColumnName("tenant_id");

        b.Property(x => x.PractitionerActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("practitioner_actor_id");

        b.Property(x => x.ProfileId)
         .HasConversion(id => id.Value, raw => PractitionerProfileId.From(raw))
         .HasColumnName("practitioner_profile_id");

        b.Property(x => x.Status).HasColumnName("status");
        b.Property(x => x.PorukaGranted).HasColumnName("poruka_granted");
        // Stored by ORDINAL, like Status above — so CollaborationPartyRole is append-only and every value
        // states its own number (AGENTS.md). Existing rows take 0 = Unknown, which is what they honestly
        // are: both invite directions were already live (#4785) and left identical rows, so there is
        // nothing to backfill from. StudioCollaboration says what Unknown allows.
        b.Property(x => x.InitiatedBy).HasColumnName("initiated_by");
        // Same ordinal storage, same 0 = Unknown default. Meaningful only while Status is Paused — the
        // aggregate clears it on Resume/End, so a stale value cannot outlive the pause it describes.
        b.Property(x => x.PausedBy).HasColumnName("paused_by");

        // #5609 — existing rows predate this column; the migration backfills them to its own run time
        // (StudioCollaboration.InvitedAt carries the honesty note).
        b.Property(x => x.InvitedAt).HasColumnName("invited_at");
        b.Property(x => x.ActivatedAt).HasColumnName("activated_at");
        b.Property(x => x.PausedAt).HasColumnName("paused_at");

        b.Ignore(x => x.DomainEvents);

        b.HasIndex(nameof(StudioCollaboration.TenantId))
         .HasDatabaseName("ix_studio_collaborations_tenant_id");
        b.HasIndex(nameof(StudioCollaboration.TenantId), nameof(StudioCollaboration.PractitionerActorId))
         .HasDatabaseName("ix_studio_collaborations_tenant_actor");
    }
}
