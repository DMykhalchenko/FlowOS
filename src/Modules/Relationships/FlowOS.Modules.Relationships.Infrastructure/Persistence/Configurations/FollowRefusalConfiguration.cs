// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class FollowRefusalConfiguration : IEntityTypeConfiguration<FollowRefusal>
{
    public void Configure(EntityTypeBuilder<FollowRefusal> b)
    {
        b.ToTable("follow_refusals", "relationships");

        b.Property(e => e.FollowerId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("follower_actor_id");

        b.Property(e => e.FollowedId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("followed_actor_id");

        b.Property(e => e.RefusedAt).HasColumnName("refused_at");

        b.HasKey(e => new { e.FollowerId, e.FollowedId });
        b.Ignore(e => e.ActorId);
    }
}
