// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrustLedgerAggregate = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustLedger;
using TrustLedgerEntryEntity = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustLedgerEntry;
using TrustLedgerIdType = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustLedgerId;
using TrustLedgerEntryIdType = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustLedgerEntryId;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class TrustLedgerConfiguration : IEntityTypeConfiguration<TrustLedgerAggregate>
{
    public void Configure(EntityTypeBuilder<TrustLedgerAggregate> b)
    {
        b.ToTable("trust_ledgers", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id)
         .HasConversion(id => id.Value, raw => TrustLedgerIdType.From(raw))
         .HasColumnName("id");

        b.Property(x => x.ActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("actor_id");

        // §6 — append-only entries via private backing field.
        b.OwnsMany<TrustLedgerEntryEntity>("_entries", e =>
        {
            e.ToTable("trust_ledger_entries", "practitioner");
            e.WithOwner().HasForeignKey("trust_ledger_id");

            e.Property(x => x.Id)
             .HasConversion(id => id.Value, raw => new TrustLedgerEntryIdType(raw))
             .HasColumnName("id");

            e.HasKey(x => x.Id);

            e.Property(x => x.ActType).HasColumnName("act_type");
            e.Property(x => x.BaseDelta).HasColumnName("base_delta").HasPrecision(18, 4);
            e.Property(x => x.Multiplier).HasColumnName("multiplier").HasPrecision(18, 4);
            // DEC-027 — frozen per-entry pricing version; never re-priced (no update path).
            e.Property(x => x.WeightVersion)
             .HasConversion(v => v.Value, raw => new WeightConfigVersion(raw))
             .HasColumnName("weight_version")
             .HasMaxLength(100);
            // DEC-029 A — opaque subject refs persist as their wrapped UUID and rehydrate through the
            // unguarded persistence boundary (FromStored), which round-trips any stored token,
            // including a future erasure sentinel that the live From() boundary would reject.
            e.Property(x => x.Signaller)
             .HasConversion(
                 subject => subject.Opaque,
                 raw => TrustSubjectRef.FromStored(raw))
             .HasColumnName("signaller_subject_ref");
            e.Property(x => x.OccurredAt).HasColumnName("occurred_at");

            // DEC-050 (the tag; its glow half is DEC-077's) — optional per-discipline tag (name only, nullable). Read-side projections group
            // entries by this column for the per-discipline glow channel; the DisciplineElement cluster
            // is resolved at read time (discipline→cluster mapping still open).
            e.Property(x => x.DisciplineName)
             .HasColumnName("discipline_name")
             .HasMaxLength(100);

            // DEC-041 — optional role + nature-matched edge kind of the originating act (nullable,
            // stored as text). The per-role projection groups by these; the single ledger is never split.
            e.Property(x => x.Role)
             .HasColumnName("act_role")
             .HasConversion<string>()
             .HasMaxLength(20);
            e.Property(x => x.EdgeKind)
             .HasColumnName("edge_kind")
             .HasConversion<string>()
             .HasMaxLength(20);

            // Subjects stored as comma-separated opaque UUIDs.
            var subjectsProp = e.Property(x => x.Subjects)
             .HasConversion(
                 list => string.Join(',', list.Select(s => s.Opaque)),
                 raw => (IReadOnlyList<TrustSubjectRef>)raw
                     .Split(',', StringSplitOptions.RemoveEmptyEntries)
                     .Select(s => TrustSubjectRef.FromStored(Guid.Parse(s)))
                     .ToList())
             .HasColumnName("subject_refs")
             .HasMaxLength(2000);
            subjectsProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<TrustSubjectRef>>(
                (a, b) => a != null && b != null && a.SequenceEqual(b),
                v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.Opaque.GetHashCode())),
                v => (IReadOnlyList<TrustSubjectRef>)v.ToList()));

            e.Ignore(x => x.EffectiveDelta);
        });

        b.Ignore(x => x.DomainEvents);
        // Both are derived over Entries and neither is ever stored — irreversibility flag 5 of the
        // trust-ledger blueprint ("no persisted balance column — never add one") covers SignedSum too:
        // a stored signed total is a second source of truth for the same immutable entry stream.
        //
        // Declared, not required: measured on #4030 by commenting the SignedSum line out and rebuilding,
        // `has-pending-model-changes` still reported clean — EF maps neither, both being get-only with no
        // backing field. Kept because the line states the rule to the next author, who is likelier to add
        // a settable cached total than to read this convention out of EF's behaviour.
        b.Ignore(x => x.Balance);
        b.Ignore(x => x.SignedSum);
        b.Ignore(x => x.Entries);

        b.HasIndex(nameof(TrustLedgerAggregate.ActorId))
         .IsUnique()
         .HasDatabaseName("ix_trust_ledgers_actor_id");
    }
}
