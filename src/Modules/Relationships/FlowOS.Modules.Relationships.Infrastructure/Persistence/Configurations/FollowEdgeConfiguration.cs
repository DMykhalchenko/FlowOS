// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class FollowEdgeConfiguration : IEntityTypeConfiguration<FollowEdge>
{
    public void Configure(EntityTypeBuilder<FollowEdge> b)
    {
        b.ToTable("follow_edges", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => FollowEdgeId.From(raw))
         .HasColumnName("id");

        b.Property(e => e.FollowerId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("follower_actor_id");

        // #2650 — the followed party is a scope-polymorphic ref (ADR-0016): an ACTOR or a STUDIO. Two
        // columns, because a discriminator that lives only in C# is a discriminator the database cannot index.
        b.Property(e => e.FollowedKind).HasColumnName("followed_kind");
        b.Property(e => e.FollowedId).HasColumnName("followed_id");

        b.Property(e => e.EstablishedAt).HasColumnName("established_at");
        b.Property(e => e.LeftOn).HasColumnName("left_on");

        // One follow per (follower, WHAT they follow). The kind is part of the key: an actor id and a tenant
        // id are different keyspaces that merely happen to be Guids, so the pair alone is not unique enough.
        b.HasIndex(nameof(FollowEdge.FollowerId), nameof(FollowEdge.FollowedKind), nameof(FollowEdge.FollowedId))
         .IsUnique()
         .HasDatabaseName("uq_follow_edges_pair");

        b.HasIndex(nameof(FollowEdge.FollowedKind), nameof(FollowEdge.FollowedId))
         .HasDatabaseName("ix_follow_edges_followed");

        b.Ignore(e => e.ActorId);
        b.Ignore(e => e.Followed);
        b.Ignore(e => e.DomainEvents);
    }
}
