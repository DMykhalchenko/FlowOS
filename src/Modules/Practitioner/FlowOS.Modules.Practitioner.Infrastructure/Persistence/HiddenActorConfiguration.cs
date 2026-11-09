// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Hiding;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class HiddenActorConfiguration : IEntityTypeConfiguration<HiddenActor>
{
    public void Configure(EntityTypeBuilder<HiddenActor> b)
    {
        b.ToTable("hidden_actors", "practitioner");
        b.HasKey(x => x.ActorId);

        // IPlatformOwned — a person; no TenantId column.
        b.Property(x => x.ActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .ValueGeneratedNever()
         .HasColumnName("actor_id");

        b.Property(x => x.Level).HasColumnName("level");
        b.Property(x => x.Version).HasColumnName("version");

        // The read is «who is hidden at or above a level» — a partial index would be over-built for a handful of rows.
        b.HasIndex(x => x.Level).HasDatabaseName("ix_hidden_actors_level");
    }
}

internal sealed class HidingProjectionStateConfiguration : IEntityTypeConfiguration<HidingProjectionState>
{
    public void Configure(EntityTypeBuilder<HidingProjectionState> b)
    {
        b.ToTable("hiding_projection_state", "practitioner");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever().HasColumnName("id");
        b.Property(x => x.SeededAtUtc).HasColumnName("seeded_at_utc");
    }
}
