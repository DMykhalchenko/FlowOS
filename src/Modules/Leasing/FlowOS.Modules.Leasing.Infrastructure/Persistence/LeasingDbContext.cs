// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class LeasingDbContext : DbContext
{
    public LeasingDbContext(DbContextOptions<LeasingDbContext> options) : base(options) { }

    public DbSet<RentCharge> RentCharges => Set<RentCharge>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<RentCharge>(b =>
        {
            b.ToTable("rent_charges", "leasing");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id)
             .HasConversion(id => id.Value, raw => new RentChargeId(raw))
             .HasColumnName("id");
            // The LANDLORD — the studio whose hall it is and the party owed (DEC-096).
            b.Property(c => c.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            // The same complex-property shape and string-valued Kind as Payments' ConnectionOwner/Payee,
            // so a charge and the rail a settlement ran through compare column-for-column.
            b.ComplexProperty(c => c.Payer, p =>
            {
                p.Property(x => x.Kind).HasColumnName("payer_kind").HasConversion<string>().HasMaxLength(32);
                p.Property(x => x.Id).HasColumnName("payer_id");
            });
            b.Property(c => c.LeaseId)
             .HasConversion(id => id.Value, raw => new HostLeaseId(raw))
             .HasColumnName("lease_id");
            b.Property(c => c.OccurrenceRef).HasColumnName("occurrence_ref").HasMaxLength(128);
            b.Property(c => c.AmountKopecks).HasColumnName("amount_kopecks");
            b.Property(c => c.Status).HasColumnName("status");
            b.Property(c => c.RecordedAt).HasColumnName("recorded_at");
            b.Property(c => c.SettledAt).HasColumnName("settled_at");
            b.Property(c => c.WaivedAt).HasColumnName("waived_at");
            b.Property(c => c.CancelledAt).HasColumnName("cancelled_at");
            b.Property(c => c.TerminalReasonCode).HasColumnName("terminal_reason_code").HasMaxLength(256);
            // Mapping hygiene (#3187): a List<object> is not a column. The outbox interceptor reads the
            // events off the tracked instance at SaveChanges, so ignoring the column still publishes them.
            b.Ignore(c => c.DomainEvents);

            b.HasIndex(nameof(RentCharge.TenantId)).HasDatabaseName("ix_rent_charges_tenant_id");
            // One charge per rented occurrence (DEC-096), held by the database and not only by the
            // application layer's find-first read: the raiser is an outbox handler and the outbox
            // delivers at least once, so two concurrent redeliveries can both pass that read. Terminal
            // rows are included deliberately — a cancelled occurrence does not recur under the same ref.
            b.HasIndex(nameof(RentCharge.TenantId), nameof(RentCharge.OccurrenceRef))
             .IsUnique()
             .HasDatabaseName("uq_rent_charges_tenant_occurrence_ref");
            b.HasIndex(nameof(RentCharge.LeaseId)).HasDatabaseName("ix_rent_charges_lease_id");

            // The PAYER's own list — the practitioner's "what do I owe" read, which crosses tenants by
            // construction (a teacher rents from several venues). EF cannot index the members of a
            // complex property, so this index is owned by the migration, exactly as
            // uq_payment_connection_owner is (see PaymentsDbContext). Anyone replacing the
            // ComplexProperty above with two scalar properties should move it back up here.
        });
    }
}
