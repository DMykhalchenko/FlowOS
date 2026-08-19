// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class TeacherStudentEdgeConfiguration : IEntityTypeConfiguration<TeacherStudentEdge>
{
    public void Configure(EntityTypeBuilder<TeacherStudentEdge> b)
    {
        b.ToTable("teacher_student_edges", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => TeacherStudentEdgeId.From(raw))
         .HasColumnName("id");

        b.Property(e => e.TeacherId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("teacher_actor_id");

        b.Property(e => e.StudentId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("student_actor_id");

        b.Property(e => e.IsTrusted).HasColumnName("is_trusted").HasDefaultValue(false);
        b.Property(e => e.EstablishedAt).HasColumnName("established_at");

        b.HasIndex(nameof(TeacherStudentEdge.TeacherId), nameof(TeacherStudentEdge.StudentId))
         .IsUnique()
         .HasDatabaseName("uq_teacher_student_edges_pair");

        b.HasIndex(nameof(TeacherStudentEdge.StudentId))
         .HasDatabaseName("ix_teacher_student_edges_student");

        b.Ignore(e => e.ActorId);
        b.Ignore(e => e.DomainEvents);
    }
}
