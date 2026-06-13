using FlowOS.BuildingBlocks.Domain.Platform;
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

        b.Property(x => x.CurrentMilestone).HasColumnName("current_milestone");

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
            e.Property(x => x.Signaller)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("signaller_actor_id");
            e.Property(x => x.OccurredAt).HasColumnName("occurred_at");

            // Participants stored as comma-separated GUIDs.
            var participantsProp = e.Property(x => x.Participants)
             .HasConversion(
                 list => string.Join(',', list.Select(p => p.Value)),
                 raw => (IReadOnlyList<PlatformActorId>)raw
                     .Split(',', StringSplitOptions.RemoveEmptyEntries)
                     .Select(s => new PlatformActorId(Guid.Parse(s)))
                     .ToList())
             .HasColumnName("participant_actor_ids")
             .HasMaxLength(2000);
            participantsProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<PlatformActorId>>(
                (a, b) => a != null && b != null && a.SequenceEqual(b),
                v => v.Aggregate(0, (h, p) => HashCode.Combine(h, p.Value.GetHashCode())),
                v => (IReadOnlyList<PlatformActorId>)v.ToList()));

            e.Ignore(x => x.EffectiveDelta);
        });

        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.Balance);
        b.Ignore(x => x.Entries);

        b.HasIndex(nameof(TrustLedgerAggregate.ActorId))
         .IsUnique()
         .HasDatabaseName("ix_trust_ledgers_actor_id");
    }
}
