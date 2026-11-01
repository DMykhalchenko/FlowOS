// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class TeacherClientProfileConfiguration : IEntityTypeConfiguration<TeacherClientProfile>
{
    public void Configure(EntityTypeBuilder<TeacherClientProfile> b)
    {
        b.ToTable("teacher_client_profiles", "relationships");
        b.HasKey(p => p.Id);

        b.Property(p => p.Id)
         .HasConversion(id => id.Value, raw => TeacherClientProfileId.From(raw))
         .HasColumnName("id");

        b.Property(p => p.TeacherId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("teacher_actor_id");

        b.Property(p => p.ClientActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("client_actor_id");

        b.Property(p => p.DisplayLabel).HasColumnName("display_label").HasMaxLength(200);
        b.Property(p => p.Note).HasColumnName("note").HasMaxLength(TeacherClientProfile.NoteMaxLength);
        b.Property(p => p.Hidden).HasColumnName("hidden").HasDefaultValue(false);
        b.Property(p => p.CreatedAtUtc).HasColumnName("created_at_utc");

        b.HasIndex(nameof(TeacherClientProfile.TeacherId), nameof(TeacherClientProfile.ClientActorId))
         .IsUnique()
         .HasDatabaseName("uq_teacher_client_profiles_pair");

        b.Ignore(p => p.ActorId);
        b.Ignore(p => p.DomainEvents);
    }
}
