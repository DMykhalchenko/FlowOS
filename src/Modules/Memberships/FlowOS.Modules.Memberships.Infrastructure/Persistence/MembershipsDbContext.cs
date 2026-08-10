using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class MembershipsDbContext : DbContext
{
    public MembershipsDbContext(DbContextOptions<MembershipsDbContext> options) : base(options) { }

    public DbSet<Membership> Memberships => Set<Membership>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<Membership>(b =>
        {
            b.ToTable("memberships", "memberships");
            b.HasKey(m => m.Id);
            b.Property(m => m.Id)
             .HasConversion(id => id.Value, raw => new MembershipId(raw))
             .HasColumnName("id");
            b.Property(m => m.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(m => m.ClientId)
             .HasConversion(id => id.Value, raw => new MembershipClientId(raw))
             .HasColumnName("client_id");
            b.Property(m => m.PlanName).HasColumnName("plan_name").HasMaxLength(128);
            b.Property(m => m.RemainingVisits).HasColumnName("remaining_visits");
            b.Property(m => m.IsUnlimited).HasColumnName("is_unlimited").HasDefaultValue(false);
            b.Property(m => m.Status).HasColumnName("status");
            b.Property(m => m.ValidFrom).HasColumnName("valid_from");
            b.Property(m => m.ValidUntil).HasColumnName("valid_until");
            b.Property(m => m.PurchasedAt).HasColumnName("purchased_at");
            b.Ignore(m => m.DomainEvents);
            // #3093 — ValidFromDate/ValidUntilDate are DERIVED from ValidFrom/ValidUntil (#3066). Ignored
            // explicitly because EF maps get-only properties by default, and a stored copy of a derived
            // value is a second source of the same truth — which drifts, and whose stored version wins.
            b.Ignore(m => m.ValidFromDate);
            b.Ignore(m => m.ValidUntilDate);

            // #3093 — THE IDEMPOTENCY OF TryConsumeVisit, MADE DURABLE.
            //
            // Its own table, keyed on (membership, attendance). That composite key IS the uniqueness
            // constraint, so a second attempt to draw a visit for the same attendance is refused BY THE
            // DATABASE — not by an in-memory set that empties on reload and cannot see a concurrent writer.
            //
            // Before this, the guarantee documented on TryConsumeVisit held only inside one loaded
            // instance. A redelivered event or a retry arrives on a fresh one, so the check it exists for
            // was exactly the check it could not perform; two simultaneous consumptions likewise both
            // passed. Either way someone's paid visit is spent twice, silently.
            b.OwnsMany(m => m.ConsumedVisits, c =>
            {
                c.ToTable("membership_consumed_visits", "memberships");
                c.WithOwner().HasForeignKey("membership_id");
                c.Property(v => v.AttendanceId).HasColumnName("attendance_id");

                // #3114 — the key is a STORE-GENERATED surrogate, not the composite
                // (membership_id, attendance_id) it used to be. That composite was entirely
                // caller-supplied, and EF classifies a child discovered on a tracked parent by whether
                // its key already carries a value: a new ConsumedVisit therefore arrived as Modified —
                // an existing row — and since all of its properties were key parts, the "update" had no
                // column to write and EF emitted NO SQL. Everything below was correct and unreachable.
                c.Property(v => v.Id).HasColumnName("id").ValueGeneratedOnAdd();
                c.HasKey(v => v.Id);

                // #3093 — UNIQUE ON THE ATTENDANCE ALONE, not on the (membership, attendance) pair.
                //
                // The composite key above only stops ONE membership drawing the same attendance twice. It
                // does not stop TWO memberships each drawing a visit for the same attendance — and that is
                // reachable: the (TenantId, ClientId) index on memberships is not unique, so a client may
                // hold several at once (owner ruling 2026-07-20: consumption draws from the one expiring
                // soonest). A retry that resolves to a different membership than the first attempt would
                // then spend two visits for one class, and the composite key would permit it.
                //
                // An attendance is one person at one class. It draws at most ONE visit, from anyone.
                // AttendanceId is a Guid and globally unique, so the constraint needs no tenant scope.
                c.HasIndex(v => v.AttendanceId)
                 .IsUnique()
                 .HasDatabaseName("ux_membership_consumed_visits_attendance");
            });
            b.Navigation(m => m.ConsumedVisits).UsePropertyAccessMode(PropertyAccessMode.Field);

            b.HasIndex(nameof(Membership.TenantId)).HasDatabaseName("ix_memberships_tenant_id");
            b.HasIndex(nameof(Membership.TenantId), nameof(Membership.ClientId))
             .HasDatabaseName("ix_memberships_tenant_client");
        });
    }
}
