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
        // #5329/DEC-123 point 3 — persisted answer to "does this teacher still have channel-right
        // for this student?"; defaults true so every pre-existing row (opened before this column
        // existed) reads as an open, unrevoked channel rather than silently gating delivery shut.
        b.Property(e => e.IsChannelOpen).HasColumnName("is_channel_open").HasDefaultValue(true);
        b.Property(e => e.PhoneDisclosureOverride).HasColumnName("phone_disclosure_override");
        b.Property(e => e.EmailDisclosureOverride).HasColumnName("email_disclosure_override");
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
