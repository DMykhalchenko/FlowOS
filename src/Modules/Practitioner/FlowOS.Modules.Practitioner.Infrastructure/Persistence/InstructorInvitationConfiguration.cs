// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Invitations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class InstructorInvitationConfiguration : IEntityTypeConfiguration<InstructorInvitation>
{
    public void Configure(EntityTypeBuilder<InstructorInvitation> b)
    {
        b.ToTable("instructor_invitations", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id)
         .HasConversion(id => id.Value, raw => InstructorInvitationId.From(raw))
         .HasColumnName("id");

        b.Property(x => x.TenantId)
         .HasConversion(id => id.Value, raw => new TenantId(raw))
         .HasColumnName("tenant_id");

        b.Property(x => x.TargetStudioInstructorId).HasColumnName("target_studio_instructor_id");
        b.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(20).IsRequired();
        b.Property(x => x.InviteeName).HasColumnName("invitee_name").HasMaxLength(120).IsRequired();

        b.Property(x => x.Token)
         .HasConversion(t => t.Value, raw => new InstructorInvitationToken(raw))
         .HasColumnName("token")
         .HasMaxLength(64)
         .IsRequired();

        // Stored by ORDINAL; InstructorInvitationStatus is append-only and states its numbers.
        b.Property(x => x.Status).HasColumnName("status");
        b.Property(x => x.CreatedAt).HasColumnName("created_at");
        b.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        b.Property(x => x.AcceptedAt).HasColumnName("accepted_at");

        // ADR-0029: two taps on one link, or a repeat racing an accept, would otherwise both win and open two
        // collaborations — the row version makes the second SaveChanges fail instead.
        b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

        b.Ignore(x => x.DomainEvents);

        // The token is looked up across tenants by an anonymous visitor, so it must be unique and indexed.
        b.HasIndex(x => x.Token).IsUnique().HasDatabaseName("ux_instructor_invitations_token");
        // One open (not accepted) invitation per placeholder: two racing "Invite" presses cannot mint two live
        // tokens. 1 = InstructorInvitationStatus.Accepted.
        b.HasIndex(nameof(InstructorInvitation.TenantId), nameof(InstructorInvitation.TargetStudioInstructorId))
         .IsUnique()
         .HasFilter("status <> 1")
         .HasDatabaseName("ux_instructor_invitations_open_target");
    }
}
