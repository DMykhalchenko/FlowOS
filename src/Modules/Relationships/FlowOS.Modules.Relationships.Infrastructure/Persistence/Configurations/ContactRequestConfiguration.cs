// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class ContactRequestConfiguration : IEntityTypeConfiguration<ContactRequest>
{
    // Named so EfContactRequestRepository can recognise ITS violation and no other (DEC-422, INV-REL-015).
    internal const string OpenPairUniqueIndex = "ux_contact_requests_open_pair";

    public void Configure(EntityTypeBuilder<ContactRequest> b)
    {
        b.ToTable("contact_requests", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => ContactRequestId.From(raw))
         .HasColumnName("id");

        // The person asked: the owner of the row (IPlatformOwned). The asker is NOT a tenant column — it is a pair of scalars, a kind and a Guid, because a platform-owned aggregate cannot carry a TenantId.
        b.Property(e => e.StudentId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("student_actor_id");

        b.Property(e => e.AskerKind)
         .HasConversion<string>()
         .HasMaxLength(8)
         .HasColumnName("asker_kind");

        b.Property(e => e.AskerId).HasColumnName("asker_id");

        b.Property(e => e.RequestedBy)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("requested_by_actor_id");

        b.Property(e => e.Reason).HasMaxLength(ContactRequest.MaxReasonLength).HasColumnName("reason");

        // STRINGS, stated here so nobody has to infer it: the numbers carry no storage meaning, and the partial indexes below filter on the literals.
        b.Property(e => e.Status)
         .HasConversion<string>()
         .HasMaxLength(16)
         .HasColumnName("status");

        b.Property(e => e.RequestedAtUtc).HasColumnName("requested_at");
        b.Property(e => e.AnsweredAtUtc).HasColumnName("answered_at");

        // xmin-backed optimistic concurrency, the contract the sibling aggregates use: two answers racing to close the same Open row load it in separate scopes, and the second commit must fail rather than overwrite — which also keeps
        // the loser's event out of the outbox.
        b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

        // One OPEN request per (asker, person). Declined and Opened rows fall out of it and free the pair; the waiting time after a decline is the handler's rule (INV-REL-015). Race-proof where the handler's check is not.
        b.HasIndex(nameof(ContactRequest.AskerKind), nameof(ContactRequest.AskerId), nameof(ContactRequest.StudentId))
         .IsUnique()
         .HasFilter($"status = '{nameof(ContactRequestStatus.Open)}'")
         .HasDatabaseName(OpenPairUniqueIndex);

        // The waiting time reads the latest DECLINED row of the pair: a partial index keeps it to the small set that matters.
        b.HasIndex(nameof(ContactRequest.AskerKind), nameof(ContactRequest.AskerId), nameof(ContactRequest.StudentId), nameof(ContactRequest.AnsweredAtUtc))
         .HasFilter($"status = '{nameof(ContactRequestStatus.Declined)}'")
         .HasDatabaseName("ix_contact_requests_declined_pair");

        b.HasIndex(nameof(ContactRequest.StudentId))
         .HasDatabaseName("ix_contact_requests_student");

        b.HasIndex(nameof(ContactRequest.RequestedBy))
         .HasDatabaseName("ix_contact_requests_requested_by");

        b.Ignore(e => e.ActorId);
        b.Ignore(e => e.Asker);
        b.Ignore(e => e.DomainEvents);
    }
}
