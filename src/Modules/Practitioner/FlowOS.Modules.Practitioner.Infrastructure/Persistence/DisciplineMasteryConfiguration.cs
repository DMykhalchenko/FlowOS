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

        b.OwnsMany<CountedOccurrence>("_countedOccurrences", c =>
        {
            c.ToTable("discipline_mastery_counted_occurrences", "practitioner");
            c.WithOwner().HasForeignKey("discipline_mastery_id");

            c.Property(x => x.OccurrenceRef)
             .HasConversion(r => r.Value, raw => new MasteryOccurrenceRef(raw))
             .HasColumnName("occurrence_ref");
            c.Property(x => x.DisciplineName).HasColumnName("discipline_name").HasMaxLength(100);
            c.Property(x => x.CountedAt).HasColumnName("counted_at");

            // The idempotency guarantee is enforced by the database as well as the aggregate: two
            // concurrent deliveries of the same OccurrenceSealed can both pass the in-memory check and
            // only the unique index stops the second from double-counting.
            c.HasKey("discipline_mastery_id", nameof(CountedOccurrence.OccurrenceRef));
        });

        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.Units);
        b.Ignore(x => x.CountedOccurrences);

        b.HasIndex(nameof(DisciplineMastery.ActorId))
         .IsUnique()
         .HasDatabaseName("ix_discipline_masteries_actor_id");
    }
}
