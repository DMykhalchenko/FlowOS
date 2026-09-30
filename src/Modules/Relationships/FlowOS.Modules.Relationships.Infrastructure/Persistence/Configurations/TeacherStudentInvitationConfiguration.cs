// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class TeacherStudentInvitationConfiguration : IEntityTypeConfiguration<TeacherStudentInvitation>
{
    public void Configure(EntityTypeBuilder<TeacherStudentInvitation> b)
    {
        b.ToTable("teacher_student_invitations", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => TeacherStudentInvitationId.From(raw))
         .HasColumnName("id");

        b.Property(e => e.TeacherId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("teacher_actor_id");

        b.Property(e => e.Token)
         .HasConversion(t => t.Value, raw => new TeacherInvitationToken(raw))
         .HasMaxLength(64)
         .HasColumnName("token");

        b.Property(e => e.InviteeName).HasMaxLength(TeacherStudentInvitation.MaxNameLength).HasColumnName("invitee_name");
        b.Property(e => e.Contact).HasMaxLength(320).HasColumnName("contact");

        // A STRING: the enum's numbers carry no storage meaning.
        b.Property(e => e.Status)
         .HasConversion<string>()
         .HasMaxLength(16)
         .HasColumnName("status");

        b.Property(e => e.CreatedAt).HasColumnName("created_at");
        b.Property(e => e.ExpiresAt).HasColumnName("expires_at");
        b.Property(e => e.AcceptedAt).HasColumnName("accepted_at");
        b.Property(e => e.AcceptedBy)
         .HasConversion(id => id.HasValue ? id.Value.Value : (Guid?)null, raw => raw.HasValue ? new PlatformActorId(raw.Value) : null)
         .HasColumnName("accepted_by_actor_id");

        b.HasIndex(e => e.Token).IsUnique().HasDatabaseName("uq_teacher_student_invitations_token");
        b.HasIndex(nameof(TeacherStudentInvitation.TeacherId), nameof(TeacherStudentInvitation.Status))
         .HasDatabaseName("ix_teacher_student_invitations_teacher_status");

        b.Ignore(e => e.ActorId);
        b.Ignore(e => e.DomainEvents);
    }
}
