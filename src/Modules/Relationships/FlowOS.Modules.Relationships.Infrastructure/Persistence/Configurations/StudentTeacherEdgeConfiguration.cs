using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class StudentTeacherEdgeConfiguration : IEntityTypeConfiguration<StudentTeacherEdge>
{
    public void Configure(EntityTypeBuilder<StudentTeacherEdge> b)
    {
        b.ToTable("student_teacher_edges", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => StudentTeacherEdgeId.From(raw))
         .HasColumnName("id");

        b.Property(e => e.StudentId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("student_actor_id");

        b.Property(e => e.TeacherId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("teacher_actor_id");

        b.Property(e => e.EstablishedAt).HasColumnName("established_at");

        b.HasIndex(nameof(StudentTeacherEdge.StudentId), nameof(StudentTeacherEdge.TeacherId))
         .IsUnique()
         .HasDatabaseName("uq_student_teacher_edges_pair");

        b.HasIndex(nameof(StudentTeacherEdge.TeacherId))
         .HasDatabaseName("ix_student_teacher_edges_teacher");

        b.Ignore(e => e.ActorId);
        b.Ignore(e => e.DomainEvents);
    }
}
