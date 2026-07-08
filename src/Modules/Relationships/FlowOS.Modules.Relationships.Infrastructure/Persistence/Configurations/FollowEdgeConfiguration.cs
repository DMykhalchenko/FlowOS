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

        b.Property(e => e.FollowedId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("followed_actor_id");

        b.Property(e => e.EstablishedAt).HasColumnName("established_at");

        b.HasIndex(nameof(FollowEdge.FollowerId), nameof(FollowEdge.FollowedId))
         .IsUnique()
         .HasDatabaseName("uq_follow_edges_pair");

        b.HasIndex(nameof(FollowEdge.FollowedId))
         .HasDatabaseName("ix_follow_edges_followed");

        b.Ignore(e => e.ActorId);
        b.Ignore(e => e.DomainEvents);
    }
}
