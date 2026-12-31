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
    public DbSet<BookingWidgetSettings> BookingWidgetSettings => Set<BookingWidgetSettings>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        // #7249 — a singleton per tenant: TenantId IS the key, one row per studio (TenantPaymentPolicy's shape).
        builder.Entity<BookingWidgetSettings>(b =>
        {
            b.ToTable("booking_widget_settings", "booking");
            b.HasKey(s => s.TenantId);
            b.Property(s => s.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            // Origins are stored as the validated strings WidgetOrigin produced; the typed view is derived.
            b.PrimitiveCollection<List<string>>("_origins").HasColumnName("origins").HasColumnType("text[]");
            b.Ignore(s => s.Origins);
            b.Ignore(s => s.Colour);
            b.Property(s => s.ColourHex).HasColumnName("colour_hex").HasMaxLength(7);
            // A STRING, so the enum is free to be reordered (AGENTS.md → Code Conventions).
            b.Property(s => s.FirstStep).HasColumnName("first_step").HasConversion<string>().HasMaxLength(16);
            b.Property(s => s.UpdatedAt).HasColumnName("updated_at");
        });

        builder.Entity<BookingAggregate>(b =>
        {
            // #8674 / AUD-BOOK-010 — a Client subject (a CRM client of a studio) always has the studio's tenant. The reverse is not a rule since DEC-276: a practitioner's booking in a
            // studio's hall is PlatformActor-subject WITH the hall's tenant, so the old «PlatformActor iff no tenant» (DEC-119) is not stated here.
            b.ToTable("bookings", "booking", t => t.HasCheckConstraint("ck_bookings_client_subject_has_tenant", "subject_kind <> 'Client' OR tenant_id IS NOT NULL"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id)
             .HasConversion(id => id.Value, raw => new BookingId(raw))
             .HasColumnName("id");
            // DEC-119 — nullable: a venue-less booking has no tenant at all. TenantId (the public,
            // non-nullable, backward-compatible property) is NOT mapped directly — it would make EF
            // materialize through a throwing getter, which breaks EF's own value-reading for every row.
            b.Property(x => x.TenantIdOrNull)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
             .HasColumnName("tenant_id");
            // DEC-119 — WHO the booking is for, stored as an opaque (kind, id) rather than a foreign
            // key: a PlatformActor subject has no tenant CRM row to reference. Kind is a STRING for
            // the reason ScheduleSlot's own SlotOwner.Kind is (#3330): an ordinal enum is append-only
            // and a reorder would silently relabel stored rows. Replaces the old client_id column —
            // ClientId (the public, backward-compatible property) is derived from this, not stored.
            //
            // Two plain scalars rather than a ComplexProperty (unlike ScheduleSlot.Owner): the
            // duplicate-booking unique indexes below need to index on subject_id directly, and this
            // EF Core version's HasIndex has no supported way to reach into a ComplexProperty's
            // sub-member (measured while writing this migration — both the lambda and dotted-string
            // overloads reject it). Booking.Subject itself stays the canonical, EF-invisible view.
            b.Property(x => x.SubjectKind).HasColumnName("subject_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(x => x.SubjectId).HasColumnName("subject_id");
            b.Ignore(x => x.Subject);
            b.Property(x => x.SlotId)
             .HasConversion(id => id.Value, raw => new SlotId(raw))
             .HasColumnName("slot_id");
            b.Property(x => x.Status).HasColumnName("status");
            b.Property(x => x.RequestedAtUtc).HasColumnName("requested_at_utc");
            b.Property(x => x.ConfirmedAtUtc).HasColumnName("confirmed_at_utc");
            b.Property(x => x.CancelledAtUtc).HasColumnName("cancelled_at_utc");
            b.Property(x => x.CancellationReasonCode).HasColumnName("cancellation_reason_code");
            // DEC-405 (#10302) — nullable smallint, no backfill: no existing booking had a choice.
            b.Property(x => x.ClassCancelOutcome).HasColumnName("class_cancel_outcome").HasConversion<short?>();
            // #7368 — when the participant first joined the online class through FlowOS. Nullable, no backfill:
            // every existing booking genuinely had no such join (the join command did not exist). Also the
            // per-(participant, slot) idempotency guard for OnlineJoined — see Booking.MarkOnlineJoined.
            b.Property(x => x.OnlineJoinedAtUtc).HasColumnName("online_joined_at_utc");
            // #11577 layer 3 — the teacher's own «оплачено» on a class with no studio; nullable, no backfill (no existing booking had it).
            b.Property(x => x.PaidOnSiteAtUtc).HasColumnName("paid_on_site_at_utc");
            // #8370 — the person chose to settle at the studio; false for every existing row.
            b.Property(x => x.PayAtStudioChosen).HasColumnName("pay_at_studio_chosen").HasDefaultValue(false);
            b.Property(x => x.Attribution)
             .HasColumnName("attribution")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => v == null ? null : System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                 v => string.IsNullOrEmpty(v) ? (AttributionInfo?)null : System.Text.Json.JsonSerializer.Deserialize<AttributionInfo?>(v, (System.Text.Json.JsonSerializerOptions?)null));
            // #12748 — the last non-direct touch, the same shape as the first.
            b.Property(x => x.LastTouch)
             .HasColumnName("last_touch")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => v == null ? null : System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                 v => string.IsNullOrEmpty(v) ? (AttributionInfo?)null : System.Text.Json.JsonSerializer.Deserialize<AttributionInfo?>(v, (System.Text.Json.JsonSerializerOptions?)null));
            // DEC-281 — the platform terms and policy accepted by the act of booking; jsonb like the attribution beside it, NULL for a door that records none.
            b.Property(x => x.Consent)
             .HasColumnName("consent")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => v == null ? null : System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                 v => string.IsNullOrEmpty(v) ? null : System.Text.Json.JsonSerializer.Deserialize<ConsentRecord>(v, (System.Text.Json.JsonSerializerOptions?)null));
            // #3106 — nullable, and NULL MEANS PAY-PER-CLASS. It is a stated answer, never "unrecorded":
            // every row written before this column existed genuinely had no membership (nothing passed
            // one, #3093/#3096), so the migration invents no backfill — writing a value in would be a
            // claim about history nobody can support.
            //
            // Deliberately a plain Guid and NOT a foreign key to memberships: Booking must not reference
            // Memberships (module boundary), the same correlation-by-id pattern SlotId already uses.
            b.Property(x => x.MembershipId).HasColumnName("membership_id");
            b.Property(x => x.TeacherMembershipId).HasColumnName("teacher_membership_id");
            // #3249 — recorded trial marker. Non-nullable, default false: every existing row was a normal
            // booking, so the migration backfills false (a truthful claim about history — none were trials).
            b.Property(x => x.IsTrial).HasColumnName("is_trial");
            // #7328 — how the booking came to exist, by ordinal (BookingSource is append-only). Non-nullable, default 0 =
            // SelfService: every existing row was made by the person or booked ahead by a host, which is what 0 states.
            b.Property(x => x.Source).HasColumnName("source").HasDefaultValue(BookingSource.SelfService);
            // #12829 — by ordinal; 0 = unknown, so every earlier row reads as unknown.
            b.Property(x => x.Author).HasColumnName("author").HasDefaultValue(BookingAuthor.Unknown);
            // #7370 / DEC-233 — how the person attends, by ordinal (AttendanceMode is append-only). Non-nullable, default 0 =
            // InPerson, as the issue fixes it for the rows that predate the column.
            b.Property(x => x.AttendanceMode).HasColumnName("attendance_mode").HasDefaultValue(AttendanceMode.InPerson);
            // #7635 — the door, by NAME (not ordinal): nullable, no backfill — a row from before the column claims no door.
            b.Property(x => x.BookedThrough).HasColumnName("booked_through").HasConversion<string>().HasMaxLength(16);
            // #11965 — the booking a move replaced; nullable, no backfill (a move made before the column is counted as before).
            b.Property(x => x.RescheduledFromBookingId).HasColumnName("rescheduled_from_booking_id");
            // D52-X70 (#12332) — no backfill: a move made before the column keeps the deadline of the class it is on.
            b.Property(x => x.MovedAfterCancellationDeadline).HasColumnName("moved_after_cancellation_deadline").HasDefaultValue(false);
            // #7675 — the student's note for the class leader. Nullable, no backfill: every existing booking
            // genuinely had none. Personal data — carried by BookingStudentNoteSet into the export, cleared by
            // the erasure handlers, and read by no query the space or another student reaches.
            b.Property(x => x.StudentNote).HasColumnName("student_note").HasMaxLength(BookingAggregate.MaxStudentNoteLength);
            b.Property(x => x.TransferMessage).HasColumnName("transfer_message").HasMaxLength(BookingAggregate.MaxTransferMessageLength);
            // #9046 layer 3 — SHA-256 hex of the personal link token; unique so a lookup by token finds one booking.
            b.Property(x => x.PersonalLinkHash).HasColumnName("personal_link_hash").HasMaxLength(BookingAggregate.PersonalLinkHashLength);
            b.HasIndex(x => x.PersonalLinkHash)
             .HasDatabaseName("ux_bookings_personal_link_hash")
             .IsUnique()
             .HasFilter("personal_link_hash IS NOT NULL");
            // #9373 — the one-time return key handed to the payment provider; see Booking.IssueReturnKey.
            b.Property(x => x.ReturnKeyHash).HasColumnName("return_key_hash").HasMaxLength(BookingAggregate.ReturnKeyHashLength);
            b.Property(x => x.ReturnKeySealedToken).HasColumnName("return_key_sealed_token").HasMaxLength(BookingAggregate.MaxSealedTokenLength);
            b.Property(x => x.ReturnKeyExpiresAtUtc).HasColumnName("return_key_expires_at_utc");
            b.Property(x => x.PaidLinkSealedToken).HasColumnName("paid_link_sealed_token").HasMaxLength(BookingAggregate.MaxSealedTokenLength);
            b.Property(x => x.ReturnedAtUtc).HasColumnName("returned_at_utc");
            b.HasIndex(x => x.ReturnKeyHash)
             .HasDatabaseName("ux_bookings_return_key_hash")
             .IsUnique()
             .HasFilter("return_key_hash IS NOT NULL");
            // DEC-394 (#9279) — an invitation of a teacher: who invited and until when the student may answer. Both null for every ordinary booking.
            b.Property(x => x.InvitedByActorId).HasColumnName("invited_by_actor_id");
            b.Property(x => x.InviteExpiresAtUtc).HasColumnName("invite_expires_at_utc");
            b.HasIndex(x => x.InviteExpiresAtUtc).HasDatabaseName("ix_bookings_open_invitations_due").HasFilter("invited_by_actor_id IS NOT NULL");
            // D52-X69 (#12188) — a transfer proposal is a held seat that also names the booking being moved and the account that answers; both null for everything else.
            b.Property(x => x.TransferFromBookingId).HasColumnName("transfer_from_booking_id");
            b.Property(x => x.TransferAnswerActorId).HasColumnName("transfer_answer_actor_id");
            b.Ignore(x => x.IsTransferProposal);
            b.Ignore(x => x.IsOpenTransferProposal);
            b.Ignore(x => x.IsInvitation);
            b.Ignore(x => x.IsOpenInvitation);
            b.Ignore(x => x.DomainEvents);
            // Computed, backward-compatible views (see the property comments above) — not real state,
            // same reasoning as DomainEvents above. TenantIdOrNull and Subject are what EF persists.
            b.Ignore(x => x.TenantId);
            b.Ignore(x => x.ClientId);

            b.HasIndex(x => x.TenantIdOrNull).HasDatabaseName("ix_bookings_tenant_id");
            b.HasIndex(x => new { x.TenantIdOrNull, x.SubjectId })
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
            //
            // DEC-119 — split into TWO partial indexes rather than one. Postgres treats distinct NULLs
            // as non-colliding in a unique index, so a single index still carrying tenant_id would
            // silently stop deduplicating venue-less bookings (every one of them has tenant_id NULL, so
            // none would ever collide with another for the same subject+slot). The tenant-scoped index
            // below is the original rule, unchanged in meaning; the venue-less one is DEC-119's new one.
            b.HasIndex(x => new { x.TenantIdOrNull, x.SubjectId, x.SlotId })
             .HasDatabaseName("ux_bookings_active_client_slot")
             .IsUnique()
             .HasFilter("status <> 2 AND tenant_id IS NOT NULL");
            b.HasIndex(x => new { x.SubjectId, x.SlotId })
             .HasDatabaseName("ux_bookings_active_actor_slot")
             .IsUnique()
             .HasFilter("status <> 2 AND tenant_id IS NULL");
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
            // DEC-282 (#8781) — (kind, id) like bookings.subject_*: a waiting person is a studio's client or a PlatformActor under the hall's tenant.
            // Kind is a string, as on bookings; every row before the column was a client's, which is what the migration's default states.
            b.Property(x => x.SubjectKind).HasColumnName("subject_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(x => x.SubjectId).HasColumnName("subject_id");
            b.Ignore(x => x.Subject);
            b.Ignore(x => x.ClientId);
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

            // ONE QUEUED ENTRY PER CLIENT AND SLOT, AND ONE PLACE PER POSITION (#8654). The join handler
            // checks both before it writes, and a check-then-act cannot be the only guard: the loser of a
            // race reaches the database and is refused here. The filter is WaitlistStatus.Queued = 0
            // (persisted by ordinal); position is unique across every status because GetNextPositionAsync
            // counts removed and promoted entries too, so a position is never reused within a slot.
            b.HasIndex(x => new { x.TenantId, x.SlotId, x.SubjectId })
             .HasDatabaseName("ux_waitlist_entries_queued_client_slot")
             .IsUnique()
             .HasFilter("status = 0");
            b.HasIndex(x => new { x.TenantId, x.SlotId, x.Position })
             .HasDatabaseName("ux_waitlist_entries_slot_position")
             .IsUnique();

            b.Ignore(x => x.DomainEvents);

            b.HasIndex(nameof(WaitlistEntry.TenantId), nameof(WaitlistEntry.SlotId))
             .HasDatabaseName("ix_waitlist_entries_tenant_slot");
            b.HasIndex(nameof(WaitlistEntry.TenantId), nameof(WaitlistEntry.SubjectId))
             .HasDatabaseName("ix_waitlist_entries_tenant_client");
        });
    }
}
