// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class TeacherClientActConfiguration : IEntityTypeConfiguration<TeacherClientAct>
{
    public void Configure(EntityTypeBuilder<TeacherClientAct> b)
    {
        b.ToTable("teacher_client_acts", "relationships");
        b.HasKey(a => a.Id);

        b.Property(a => a.Id)
         .HasConversion(id => id.Value, raw => TeacherClientActId.From(raw))
         .HasColumnName("id");

        b.Property(a => a.TeacherId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("teacher_actor_id");

        b.Property(a => a.ClientActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("client_actor_id");

        b.Property(a => a.EdgeKind).HasColumnName("edge_kind").HasConversion<string>();
        b.Property(a => a.OccurrenceRef).HasColumnName("occurrence_ref");
        b.Property(a => a.OccurredAtUtc).HasColumnName("occurred_at_utc");

        // Idempotent append (DEC-097) — a retry of the same (teacher, client, occurrence) is a no-op.
        b.HasIndex(nameof(TeacherClientAct.TeacherId), nameof(TeacherClientAct.ClientActorId), nameof(TeacherClientAct.OccurrenceRef))
         .IsUnique()
         .HasDatabaseName("uq_teacher_client_acts_triple");

        // GetClientRelationshipsForTeacherQuery's group-by (INV-REL-003 — joins only on TeacherId).
        b.HasIndex(nameof(TeacherClientAct.TeacherId))
         .HasDatabaseName("ix_teacher_client_acts_teacher");

        b.Ignore(a => a.ActorId);
        b.Ignore(a => a.DomainEvents);
    }
}
