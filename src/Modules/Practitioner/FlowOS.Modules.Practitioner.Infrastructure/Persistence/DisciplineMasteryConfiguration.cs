// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Mastery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class DisciplineMasteryConfiguration : IEntityTypeConfiguration<DisciplineMastery>
{
    public void Configure(EntityTypeBuilder<DisciplineMastery> b)
    {
        b.ToTable("discipline_masteries", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id)
         .HasConversion(id => id.Value, raw => DisciplineMasteryId.From(raw))
         .HasColumnName("id");

        // IPlatformOwned — mastery follows the person across every studio; no TenantId column.
        b.Property(x => x.ActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("actor_id");

        b.OwnsMany<DisciplineMasteryUnit>("_units", u =>
        {
            u.ToTable("discipline_mastery_units", "practitioner");
            u.WithOwner().HasForeignKey("discipline_mastery_id");

            u.Property(x => x.DisciplineName).HasColumnName("discipline_name").HasMaxLength(100);
            u.Property(x => x.Units).HasColumnName("units");
            u.Property(x => x.GrantedAt).HasColumnName("granted_at");
            u.Property(x => x.LastIncrementedAt).HasColumnName("last_incremented_at");

            u.HasKey("discipline_mastery_id", nameof(DisciplineMasteryUnit.DisciplineName));
        });

        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.Units);

        b.HasIndex(nameof(DisciplineMastery.ActorId))
         .IsUnique()
         .HasDatabaseName("ix_discipline_masteries_actor_id");
    }
}

internal sealed class MasteryOccurrenceCreditConfiguration : IEntityTypeConfiguration<MasteryOccurrenceCredit>
{
    public void Configure(EntityTypeBuilder<MasteryOccurrenceCredit> b)
    {
        b.ToTable("mastery_occurrence_credits", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id");

        b.Property(x => x.ActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("actor_id");

        // Round-trips any stored token through the unguarded constructor rather than From(), which
        // rejects an empty ref at the live boundary — the persistence boundary must not re-validate.
        b.Property(x => x.OccurrenceRef)
         .HasConversion(r => r.Value, raw => new MasteryOccurrenceRef(raw))
         .HasColumnName("occurrence_ref");

        b.Property(x => x.DisciplineName).HasColumnName("discipline_name").HasMaxLength(100);
        // DEC-384 — the practice folded to one spelling; part of the dedup key, so a class of several parts can credit each practice once.
        b.Property(x => x.DisciplineKey).HasColumnName("discipline_key").HasMaxLength(100);
        b.Property(x => x.CountedAt).HasColumnName("counted_at");

        // THE idempotency guarantee for "+1 per completed event". Two concurrent deliveries of the same
        // OccurrenceSealed can both read "not yet credited"; only this index refuses the second. Per practice (DEC-384): one occurrence of
        // several parts credits each distinct practice once.
        b.HasIndex(nameof(MasteryOccurrenceCredit.ActorId), nameof(MasteryOccurrenceCredit.OccurrenceRef), nameof(MasteryOccurrenceCredit.DisciplineKey))
         .IsUnique()
         .HasDatabaseName("ix_mastery_occurrence_credits_actor_occurrence_discipline");
    }
}
