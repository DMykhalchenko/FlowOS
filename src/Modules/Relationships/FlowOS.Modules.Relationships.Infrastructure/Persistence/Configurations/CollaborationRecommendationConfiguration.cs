// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class CollaborationRecommendationConfiguration : IEntityTypeConfiguration<CollaborationRecommendation>
{
    // Named so EfCollaborationRecommendationRepository can recognise ITS violation and no other (INV-REL-011).
    internal const string OpenOrDismissedUniqueIndex = "ux_collaboration_recommendations_open_or_dismissed";

    public void Configure(EntityTypeBuilder<CollaborationRecommendation> b)
    {
        b.ToTable("collaboration_recommendations", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => CollaborationRecommendationId.From(raw))
         .HasColumnName("id");

        b.Property(e => e.RecommenderId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("recommender_actor_id");

        b.Property(e => e.PractitionerId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("practitioner_actor_id");

        b.Property(e => e.StudioId).HasColumnName("studio_id");

        // STRINGS, stated here so nobody has to infer it: the numbers carry no storage meaning, and the partial
        // index below filters on the literals.
        b.Property(e => e.Direction)
         .HasConversion<string>()
         .HasMaxLength(24)
         .HasColumnName("direction");

        b.Property(e => e.Status)
         .HasConversion<string>()
         .HasMaxLength(16)
         .HasColumnName("status");

        b.Property(e => e.Note).HasMaxLength(CollaborationRecommendation.MaxNoteLength).HasColumnName("note");
        b.Property(e => e.RecommendedAtUtc).HasColumnName("recommended_at");
        b.Property(e => e.ResolvedAtUtc).HasColumnName("resolved_at");

        // xmin-backed optimistic concurrency, the contract SessionInterestRequest uses (#6234): the expiry sweep, a
        // recipient's Dismiss and the Supersede consumer can load the SAME Open row in separate scopes, and the
        // second commit must fail rather than overwrite — which also keeps the loser's event out of the outbox.
        b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

        // INV-REL-011 — one Open OR Dismissed row per (recommender, direction, studio, practitioner). Dismissed is
        // the permanent per-recommender block, so the same index holds the dedup and the block; Expired and
        // Superseded fall out of it and free the pair. Race-proof where the handler's check is not.
        b.HasIndex(
             nameof(CollaborationRecommendation.RecommenderId),
             nameof(CollaborationRecommendation.Direction),
             nameof(CollaborationRecommendation.StudioId),
             nameof(CollaborationRecommendation.PractitionerId))
         .IsUnique()
         .HasFilter($"status IN ('{nameof(RecommendationStatus.Open)}', '{nameof(RecommendationStatus.Dismissed)}')")
         .HasDatabaseName(OpenOrDismissedUniqueIndex);

        // Serves the per-recipient cap (INV-REL-012), the pair's Supersede read and the expiry sweep: all of them
        // read Open rows only, so a partial index keeps it to the small live set.
        b.HasIndex(nameof(CollaborationRecommendation.StudioId), nameof(CollaborationRecommendation.PractitionerId))
         .HasFilter($"status = '{nameof(RecommendationStatus.Open)}'")
         .HasDatabaseName("ix_collaboration_recommendations_open_pair");

        b.HasIndex(nameof(CollaborationRecommendation.RecommenderId))
         .HasDatabaseName("ix_collaboration_recommendations_recommender");

        b.Ignore(e => e.ActorId);
        b.Ignore(e => e.RecipientIsPractitioner);
        b.Ignore(e => e.RecipientId);
        b.Ignore(e => e.ExpiresAtUtc);
        b.Ignore(e => e.DomainEvents);
    }
}
