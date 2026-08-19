// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Booking.Infrastructure.Persistence;

public sealed class BookingDbContext : DbContext
{
    public BookingDbContext(DbContextOptions<BookingDbContext> options) : base(options) { }

    public DbSet<BookingAggregate> Bookings => Set<BookingAggregate>();
    public DbSet<WaitlistEntry> WaitlistEntries => Set<WaitlistEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<BookingAggregate>(b =>
        {
            b.ToTable("bookings", "booking");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id)
             .HasConversion(id => id.Value, raw => new BookingId(raw))
             .HasColumnName("id");
            b.Property(x => x.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(x => x.ClientId)
             .HasConversion(id => id.Value, raw => new ClientId(raw))
             .HasColumnName("client_id");
            b.Property(x => x.SlotId)
             .HasConversion(id => id.Value, raw => new SlotId(raw))
             .HasColumnName("slot_id");
            b.Property(x => x.Status).HasColumnName("status");
            b.Property(x => x.RequestedAtUtc).HasColumnName("requested_at_utc");
            b.Property(x => x.ConfirmedAtUtc).HasColumnName("confirmed_at_utc");
            b.Property(x => x.CancelledAtUtc).HasColumnName("cancelled_at_utc");
            b.Property(x => x.CancellationReasonCode).HasColumnName("cancellation_reason_code");
            b.Property(x => x.Attribution)
             .HasColumnName("attribution")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => v == null ? null : System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                 v => string.IsNullOrEmpty(v) ? (AttributionInfo?)null : System.Text.Json.JsonSerializer.Deserialize<AttributionInfo?>(v, (System.Text.Json.JsonSerializerOptions?)null));
            // #3106 — nullable, and NULL MEANS PAY-PER-CLASS. It is a stated answer, never "unrecorded":
            // every row written before this column existed genuinely had no membership (nothing passed
            // one, #3093/#3096), so the migration invents no backfill — writing a value in would be a
            // claim about history nobody can support.
            //
            // Deliberately a plain Guid and NOT a foreign key to memberships: Booking must not reference
            // Memberships (module boundary), the same correlation-by-id pattern SlotId already uses.
            b.Property(x => x.MembershipId).HasColumnName("membership_id");
            // #3249 — recorded trial marker. Non-nullable, default false: every existing row was a normal
            // booking, so the migration backfills false (a truthful claim about history — none were trials).
            b.Property(x => x.IsTrial).HasColumnName("is_trial");
            b.Ignore(x => x.DomainEvents);

            b.HasIndex(nameof(BookingAggregate.TenantId)).HasDatabaseName("ix_bookings_tenant_id");
            b.HasIndex(nameof(BookingAggregate.TenantId), nameof(BookingAggregate.ClientId))
             .HasDatabaseName("ix_bookings_tenant_client");

            // #3291 — the duplicate-booking rule, enforced by the DATABASE and not only by
            // Booking.Confirm's HasActiveBookingForSlotAsync check. That check is check-then-act: two
            // concurrent confirms both pass it and both insert, which is how a client ends up holding two
            // active bookings for one class (#3288 had to make the feed survive exactly that).
            //
            // PARTIAL, on purpose: the guard excludes only Cancelled, so cancel-then-rebook is legal and
            // must stay legal — a Cancelled row may sit beside an active one. The filter is written against
            // the ORDINAL 2 because Status is persisted as the enum's number, not its name; that is safe
            // only because the enum is append-only (AGENTS.md) — renaming Cancelled is free, renumbering it
            // would silently redefine this index.
            b.HasIndex(nameof(BookingAggregate.TenantId), nameof(BookingAggregate.ClientId), nameof(BookingAggregate.SlotId))
             .HasDatabaseName("ux_bookings_active_client_slot")
             .IsUnique()
             .HasFilter("status <> 2");
        });

        builder.Entity<WaitlistEntry>(b =>
        {
            b.ToTable("waitlist_entries", "booking");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id)
             .HasConversion(id => id.Value, raw => new WaitlistEntryId(raw))
             .HasColumnName("id");
            b.Property(x => x.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(x => x.ClientId)
             .HasConversion(id => id.Value, raw => new ClientId(raw))
             .HasColumnName("client_id");
            b.Property(x => x.SlotId)
             .HasConversion(id => id.Value, raw => new SlotId(raw))
             .HasColumnName("slot_id");
            b.Property(x => x.Status).HasColumnName("status");
            b.Property(x => x.Position).HasColumnName("position");
            b.Property(x => x.JoinedAtUtc).HasColumnName("joined_at_utc");
            b.Property(x => x.PromotedAtUtc).HasColumnName("promoted_at_utc");
            b.Property(x => x.PromotionExpiresAtUtc).HasColumnName("promotion_expires_at_utc");
            b.Property(x => x.PromotedForBookingId)
             .HasConversion(id => id!.Value.Value, raw => new BookingId(raw))
             .HasColumnName("promoted_for_booking_id");
            b.Property(x => x.RemovedAtUtc).HasColumnName("removed_at_utc");
            b.Property(x => x.RemovalReasonCode).HasColumnName("removal_reason_code");

            // ONE FREED SEAT IS ANSWERED ONCE (#2575). The database refuses the second promotion for a
            // cancellation, so a redelivered event cannot promote another person — a check in the
            // handler alone would race with itself. NULL is not a value in a Postgres unique index, so
            // the many entries that were never promoted do not collide with each other.
            b.HasIndex(x => new { x.TenantId, x.PromotedForBookingId })
             .IsUnique()
             .HasDatabaseName("ix_waitlist_entries_promoted_for_booking");

            b.Ignore(x => x.DomainEvents);

            b.HasIndex(nameof(WaitlistEntry.TenantId), nameof(WaitlistEntry.SlotId))
             .HasDatabaseName("ix_waitlist_entries_tenant_slot");
            b.HasIndex(nameof(WaitlistEntry.TenantId), nameof(WaitlistEntry.ClientId))
             .HasDatabaseName("ix_waitlist_entries_tenant_client");
        });
    }
}
