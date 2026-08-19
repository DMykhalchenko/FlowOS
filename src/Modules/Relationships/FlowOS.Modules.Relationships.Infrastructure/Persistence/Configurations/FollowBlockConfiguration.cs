// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class FollowBlockConfiguration : IEntityTypeConfiguration<FollowBlock>
{
    public void Configure(EntityTypeBuilder<FollowBlock> b)
    {
        b.ToTable("follow_blocks", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => FollowBlockId.From(raw))
         .HasColumnName("id");

        b.Property(e => e.BlockerId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("blocker_actor_id");

        b.Property(e => e.BlockedId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("blocked_actor_id");

        b.Property(e => e.EstablishedAt).HasColumnName("established_at");

        b.HasIndex(nameof(FollowBlock.BlockerId), nameof(FollowBlock.BlockedId))
         .IsUnique()
         .HasDatabaseName("uq_follow_blocks_pair");

        b.HasIndex(nameof(FollowBlock.BlockedId))
         .HasDatabaseName("ix_follow_blocks_blocked");

        b.Ignore(e => e.ActorId);
        b.Ignore(e => e.DomainEvents);
    }
}
