// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Hiding;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Text.Json;
using HallId = FlowOS.Modules.Scheduling.Domain.ValueObjects.HallId;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class SchedulingDbContext : DbContext
{
    private static readonly JsonSerializerOptions GeoJsonOptions = new();

    public SchedulingDbContext(DbContextOptions<SchedulingDbContext> options) : base(options) { }

    public DbSet<ScheduleSlot> ScheduleSlots => Set<ScheduleSlot>();
    public DbSet<HiddenActor> HiddenActors => Set<HiddenActor>();
    public DbSet<HidingProjectionState> HidingProjectionStates => Set<HidingProjectionState>();
    public DbSet<SlotHostingRequest> SlotHostingRequests => Set<SlotHostingRequest>();
    public DbSet<SubstitutionRequest> SubstitutionRequests => Set<SubstitutionRequest>();
    public DbSet<StudioInstructor> StudioInstructors => Set<StudioInstructor>();
    public DbSet<Hall> Halls => Set<Hall>();
    public DbSet<PractitionerAvailability> PractitionerAvailabilities => Set<PractitionerAvailability>();
    public DbSet<PersonOccurrenceRelation> PersonOccurrenceRelations => Set<PersonOccurrenceRelation>();
    public DbSet<LeasedHostGrant> LeasedHostGrants => Set<LeasedHostGrant>();
    internal DbSet<SlotLeaderWindow> SlotLeaderWindows => Set<SlotLeaderWindow>();

    // DEC-384 item 3 / #7345 — the leader windows are a projection of the slots saved in this unit of work, rewritten in the SAME transaction: the old rows of
    // every added, changed or removed slot are deleted first, then the rows of the slots that stay are inserted with the slot itself. The exclusion constraint on
    // the table (ex_slot_leader_windows_no_overlap) is the floor under SlotAvailabilityGuard, as the slot-level instructor constraint was before it.
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var touched = ChangeTracker.Entries<ScheduleSlot>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        if (touched.Count == 0)
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);

        // The caller may already hold a transaction (the hall lock opens one); then the delete below and the save are inside it. Otherwise this one is.
        await using var ownTransaction = Database.CurrentTransaction is null
            ? await Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;

        foreach (var entry in touched.Where(e => e.State is EntityState.Modified or EntityState.Deleted))
        {
            var slotId = entry.Entity.Id.Value;
            await Database.ExecuteSqlAsync(
                $"DELETE FROM scheduling.slot_leader_windows WHERE slot_id = {slotId}", cancellationToken).ConfigureAwait(false);
        }

        // The DELETE above is raw SQL, so rows this context wrote on an earlier save are still tracked and would collide with the new ones on
        // (slot_id, part_order) — #8928. Detach them first; the table already holds what the DELETE left.
        var touchedIds = touched.Select(e => e.Entity.Id).ToHashSet();
        foreach (var stale in ChangeTracker.Entries<SlotLeaderWindow>().Where(e => touchedIds.Contains(e.Entity.SlotId)).ToList())
            stale.State = EntityState.Detached;

        foreach (var entry in touched.Where(e => e.State is EntityState.Added or EntityState.Modified))
            SlotLeaderWindows.AddRange(LeaderWindowsOf(entry.Entity));

        var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);

        if (ownTransaction is not null)
            await ownTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return saved;
    }

    // One row per part that has a leader, over that part's window; nothing for a cancelled class, a class with no studio, or a class with no time yet.
    internal static IEnumerable<SlotLeaderWindow> LeaderWindowsOf(ScheduleSlot slot)
    {
        if (slot.Status == ScheduleSlotStatus.Cancelled || slot.TenantId is not { } tenant || slot.TimeRange is not { } range)
            yield break;

        var start = range.StartUtc;
        foreach (var part in slot.EffectiveParts)
        {
            var end = start.AddMinutes(part.Minutes);
            if (part.LeaderId is { } leader)
                yield return new SlotLeaderWindow
                {
                    SlotId = slot.Id,
                    PartOrder = part.Order,
                    TenantId = tenant.Value,
                    InstructorId = leader.Value,
                    StartUtc = start,
                    EndUtc = end,
                };

            start = end;
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        // #9975, DEC-139 — this module's local projection of hidden actors.
        builder.ApplyConfiguration(new HiddenActorConfiguration());
        builder.ApplyConfiguration(new HidingProjectionStateConfiguration());

        // ADR-0029 / #8795 — the exclusion constraints of ScheduleSlot (hall, instructor) need GiST over plain equality types.
        builder.HasPostgresExtension("btree_gist");

        builder.Entity<SlotLeaderWindow>(b =>
        {
            b.ToTable("slot_leader_windows", "scheduling");
            b.HasKey(w => new { w.SlotId, w.PartOrder });
            b.Property(w => w.SlotId).HasConversion(id => id.Value, raw => new ScheduleSlotId(raw)).HasColumnName("slot_id");
            b.Property(w => w.PartOrder).HasColumnName("part_order");
            b.Property(w => w.TenantId).HasColumnName("tenant_id");
            b.Property(w => w.InstructorId).HasColumnName("instructor_id");
            b.Property(w => w.StartUtc).HasColumnName("start_utc");
            b.Property(w => w.EndUtc).HasColumnName("end_utc");
            // The exclusion constraint ex_slot_leader_windows_no_overlap is SQL in the migration (EF has no model for it), like the slots' hall one.
            b.HasIndex(w => new { w.TenantId, w.InstructorId }).HasDatabaseName("ix_slot_leader_windows_tenant_instructor");
        });

        builder.Entity<ScheduleSlot>(b =>
        {
            // #6978 — defence in depth under INV-SCH-008/009/010: the aggregate already refuses these shapes,
            // the constraints keep a hand-written UPDATE from producing a link-less online class or an
            // online class with a hall.
            b.ToTable("schedule_slots", "scheduling", t =>
            {
                t.HasCheckConstraint("ck_schedule_slots_online_link", "(format IN ('Online', 'Hybrid')) = (meeting_link IS NOT NULL)");
                t.HasCheckConstraint("ck_schedule_slots_online_no_hall", "format <> 'Online' OR hall_id IS NULL");
            });
            b.HasKey(s => s.Id);
            b.Property(s => s.Id)
             .HasConversion(id => id.Value, raw => new ScheduleSlotId(raw))
             .HasColumnName("id");
            // #4952/DEC-109 — nullable: a venue-less slot has no tenant at all.
            b.Property(s => s.TenantId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
             .HasColumnName("tenant_id");
            b.Property(s => s.Title).HasColumnName("title").HasMaxLength(120);
            b.Property(s => s.Status).HasColumnName("status");
            b.Property(s => s.Capacity).HasColumnName("capacity");
            // #7306 — true from CreateDraft until the draft is first opened: the slot has not announced itself yet
            // (no ScheduleCreated), so OpenBooking must. Default false: every existing row was created whole.
            b.Property(s => s.CreationPending).HasColumnName("creation_pending").HasDefaultValue(false);
            b.Property(s => s.InstructorId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new StudioInstructorId(raw.Value) : (StudioInstructorId?)null)
             .HasColumnName("instructor_id");
            // DEC-255 D21-S6 (#7427) — who was first assigned to lead; null on a class whose leader was never replaced.
            b.Property(s => s.OriginalLeaderId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new StudioInstructorId(raw.Value) : (StudioInstructorId?)null)
             .HasColumnName("original_leader_id");
            b.Property(s => s.LeaderReplacedAtUtc).HasColumnName("leader_replaced_at_utc");
            b.Property(s => s.LeaderCannotComeAtUtc).HasColumnName("leader_cannot_come_at_utc");
            b.Property(s => s.RecurrenceGroupId).HasColumnName("recurrence_group_id");
            b.Property(s => s.CopiedFrom)
             .HasConversion(id => id!.Value.Value, raw => new ScheduleSlotId(raw))
             .HasColumnName("copied_from_slot_id");
            // #2534/#4952 — a tenant-owned slot usually has a space; a venue-less (DEC-107/DEC-109) or
            // off-site slot has none.
            b.Property(s => s.HallId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new HallId(raw.Value) : (HallId?)null)
             .HasColumnName("hall_id");
            // #11695 — the rented hall a draft is meant for; both null on every other slot.
            b.Property(s => s.PlannedHallStudioId).HasColumnName("planned_hall_studio_id");
            b.Property(s => s.PlannedHallId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new HallId(raw.Value) : (HallId?)null)
             .HasColumnName("planned_hall_id");
            b.Ignore(s => s.PlannedLeasedHall);
            // DEC-109/#4952 — optional GPS point for a street/outdoor/pop-up slot. Same JSON-column shape
            // as HostFacet's own GeoCoordinates? mapping (Practitioner module) — the pair-or-nothing
            // constraint already lives in the VO's own construction, not in a second column pair here.
            b.Property(s => s.GeoLocation)
             .HasConversion(
                 v => v.HasValue ? JsonSerializer.Serialize(v.Value, GeoJsonOptions) : null,
                 s => string.IsNullOrEmpty(s) ? default(FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates?) : JsonSerializer.Deserialize<FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates>(s, GeoJsonOptions))
             .HasColumnName("geo_location")
             .HasColumnType("jsonb")
             .IsRequired(false);
            b.Property(s => s.GeoLocation)
             .Metadata.SetValueComparer(new ValueComparer<FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates?>(
                 (a, b2) => a.Equals(b2),
                 v => v.HasValue ? v.Value.GetHashCode() : 0,
                 v => v));
            b.Property(s => s.Location).HasColumnName("location").HasMaxLength(200);
            b.Property(s => s.Discipline).HasColumnName("discipline").HasMaxLength(120);
            // DEC-229 item 3 (#7345) — the class as parts. Whole-list jsonb, not OwnsMany: SlotPart is a `readonly record struct`
            // with no identity, replaced as a whole (the shape PractitionerAvailability.Ranges already took). `'[]'` is "no parts
            // given", which is every slot that existed before this column.
            var parts = b.Property(s => s.Parts)
             .HasColumnName("parts")
             .HasColumnType("jsonb")
             .HasConversion(
                 list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                 json => DeserializeParts(json))
             .HasDefaultValueSql("'[]'::jsonb");
            parts.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<SlotPart>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h2, p2) => HashCode.Combine(h2, p2.GetHashCode())),
                v => (IReadOnlyList<SlotPart>)v.ToList()));
            var audiences = b.Property(s => s.Audiences)
             .HasColumnName("audiences")
             .HasColumnType("jsonb")
             .HasConversion(
                 list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                 json => DeserializeDisciplines(json))
             .HasDefaultValueSql("'[]'::jsonb");
            audiences.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<string>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h3, a3) => HashCode.Combine(h3, a3.GetHashCode())),
                v => (IReadOnlyList<string>)v.ToList()));
            b.Property(s => s.PriceKopecks).HasColumnName("price_kopecks");
            b.Property(s => s.Description).HasColumnName("description").HasMaxLength(2000);
            b.Property(s => s.CoverImageUrl).HasColumnName("cover_image_url").HasMaxLength(2048);
            b.Property(s => s.WhatToBring).HasColumnName("what_to_bring").HasMaxLength(ScheduleSlot.WhatToBringMaxLength);
            // #3330 — persisted as a STRING, not ordinal: three values with no lifecycle ordering, so a
            // string sidesteps the append-only-enum renumbering trap entirely (AGENTS.md, #3087).
            b.Property(s => s.EventType).HasColumnName("event_type").HasConversion<string>().HasMaxLength(32);
            b.Property(s => s.IncludeInPublicFeed).HasColumnName("include_in_public_feed").HasDefaultValue(true);
            b.Property(s => s.ByInvitation).HasColumnName("by_invitation").HasDefaultValue(false);
            b.Property(s => s.Confidential).HasColumnName("confidential").HasDefaultValue(false);
            b.Property(s => s.ConfidentialByDefault).HasColumnName("confidential_by_default").HasDefaultValue(false);
            b.Ignore(s => s.IsConfidential);
            // #6978 / DEC-163 — a STRING, not ordinal, so the column has no renumbering trap (the OUTBOX
            // still serialises the enum by ordinal; ClassFormat pins its numbers for that). Existing rows
            // are all in-person, which is the default the migration backfills.
            b.Property(s => s.Format).HasColumnName("format").HasConversion<string>().HasMaxLength(16)
             .HasDefaultValue(ClassFormat.InPerson);
            b.Property(s => s.MovedOnlineAtUtc).HasColumnName("moved_online_at_utc");
            b.Property(s => s.OriginalStart).HasColumnName("original_start_utc");
            b.Property(s => s.ResumeAtUtc).HasColumnName("resume_at_utc");
            b.Property(s => s.AlarmSinceUtc).HasColumnName("alarm_since_utc");
            b.Property(s => s.BookingOpenedAtUtc).HasColumnName("booking_opened_at_utc");
            // D52-B1 / #10300 — the «Скасувати, якщо мало записів» rule: both null = off (every row before it).
            b.Property(s => s.MinBookingsCount).HasColumnName("min_bookings_count");
            b.Property(s => s.MinBookingsHoursBefore).HasColumnName("min_bookings_hours_before");
            b.Property(s => s.MinBookingsCheckedAtUtc).HasColumnName("min_bookings_checked_at_utc");
            // #13155 (D52-X104) — the «Нагадати» minimum; null = no reminder (every row before it).
            b.Property(s => s.RemindBelowCount).HasColumnName("remind_below_count");
            b.Ignore(s => s.MinBookings);
            b.Property(s => s.MeetingLink)
             .HasConversion(
                 v => v.HasValue ? v.Value.Value : null,
                 s => string.IsNullOrEmpty(s) ? default(MeetingLink?) : MeetingLink.Create(s))
             .HasColumnName("meeting_link")
             .HasMaxLength(MeetingLink.MaxLength)
             .IsRequired(false);
            // #7422 / DEC-249 D21-K1 — the visiting teacher who organised a HostStudio class, set only by
            // CreateHostedClass (the confirmation of a SlotHostingRequest). Null on every other slot; an opaque
            // actor id, never a cross-context FK, like Owner.Id/Organizer.Id.
            b.Property(s => s.OrganisingTeacherActorId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new PlatformActorId(raw.Value) : (PlatformActorId?)null)
             .HasColumnName("organising_teacher_actor_id");
            // TRC-ICAL-FEED-001 (#4405) — LAST-MODIFIED/SEQUENCE source for the public iCal feed.
            b.Property(s => s.UpdatedAt).HasColumnName("updated_at");
            b.Property(s => s.Sequence).HasColumnName("sequence").HasDefaultValue(0);

            b.ComplexProperty(s => s.TimeRange, tr =>
            {
                tr.Property(t => t.StartUtc).HasColumnName("start_utc");
                tr.Property(t => t.EndUtc).HasColumnName("end_utc");
            });

            // DEC-094 rule 1 (#4543) — WHO owns the event, stored as an opaque (kind, id) rather than a
            // foreign key: SlotOwnerKind.Practitioner keys a PlatformActorId, which lives in another
            // DbContext this one must never join to. Kind is a STRING for the reason EventType is
            // (#3330): an ordinal enum is append-only and a reorder silently relabels stored rows.
            b.ComplexProperty(s => s.Owner, o =>
            {
                o.Property(x => x.Kind).HasColumnName("owner_kind").HasConversion<string>().HasMaxLength(32);
                o.Property(x => x.Id).HasColumnName("owner_id");
            });

            // DEC-249 item 6 (#7421) — WHO organises the event, stored next to the owner as the same opaque
            // (kind, id) shape and for the same boundary/ordinal reasons (SlotOrganizerKind is a STRING here).
            b.ComplexProperty(s => s.Organizer, o =>
            {
                o.Property(x => x.Kind).HasColumnName("organizer_kind").HasConversion<string>().HasMaxLength(32);
                o.Property(x => x.Id).HasColumnName("organizer_id");
            });

            // DEC-250 (#7423) — the slot's payment terms. Enums as STRINGS (like EventType/Format/Owner.Kind),
            // so the ordinal is not load-bearing; the trial percent is a small integer (0 for None/Free).
            // Never null — every row carries the backfilled default (OnSite + None).
            b.ComplexProperty(s => s.PaymentTerms, pt =>
            {
                pt.Property(x => x.Timing).HasColumnName("payment_timing").HasConversion<string>().HasMaxLength(16);
                pt.Property(x => x.TrialKind).HasColumnName("trial_kind").HasConversion<string>().HasMaxLength(16);
                pt.Property(x => x.TrialPercent).HasColumnName("trial_percent");
            });

            b.Ignore(s => s.DomainEvents);

            b.HasIndex(nameof(ScheduleSlot.TenantId)).HasDatabaseName("ix_schedule_slots_tenant_id");
        });

        // #7422 / DEC-249 D21-K1 — a teacher's request to run a class in a foreign studio. Tenant-owned by the
        // TARGET studio; the requester travels as an opaque PlatformActorId (no cross-context FK). The proposed
        // class is held inline (flat columns, like ScheduleSlot's own), so EF binds it without the
        // constructor-complex-type hazard (#7423). Enums are STRINGS, like ScheduleSlot's — the ordinal is not
        // load-bearing and events never carry these VOs.
        builder.Entity<SlotHostingRequest>(b =>
        {
            b.ToTable("slot_hosting_requests", "scheduling");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new SlotHostingRequestId(raw))
             .HasColumnName("id");
            b.Property(r => r.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(r => r.RequesterActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("requester_actor_id");
            b.Property(r => r.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(16);
            b.Property(r => r.Title).HasColumnName("title").HasMaxLength(120);
            b.Property(r => r.Capacity).HasColumnName("capacity");
            b.Property(r => r.Discipline).HasColumnName("discipline").HasMaxLength(120);
            b.Property(r => r.PriceKopecks).HasColumnName("price_kopecks");
            b.Property(r => r.Description).HasColumnName("description").HasMaxLength(2000);
            b.Property(r => r.CoverImageUrl).HasColumnName("cover_image_url").HasMaxLength(2048);
            b.Property(r => r.EventType).HasColumnName("event_type").HasConversion<string>().HasMaxLength(32);
            b.Property(r => r.Format).HasColumnName("format").HasConversion<string>().HasMaxLength(16);
            // The raw meeting link for an online class (the aggregate holds a string, not the MeetingLink VO —
            // it is resolved into one only when the slot is minted at Confirm). Null for an in-person class.
            b.Property(r => r.MeetingLink).HasColumnName("meeting_link").HasMaxLength(MeetingLink.MaxLength);
            b.Property(r => r.ByInvitation).HasColumnName("by_invitation");
            b.Property(r => r.ResponseDeadlineUtc).HasColumnName("response_deadline_utc");
            b.Property(r => r.PublishedSlotId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new ScheduleSlotId(raw.Value) : (ScheduleSlotId?)null)
             .HasColumnName("published_slot_id");
            b.Property(r => r.RequestedAt).HasColumnName("requested_at");
            b.Property(r => r.DecidedAt).HasColumnName("decided_at");
            b.Property(r => r.CancelledAt).HasColumnName("cancelled_at");
            b.Property(r => r.CancelledBy).HasColumnName("cancelled_by").HasConversion<string>().HasMaxLength(16);
            b.Property(r => r.ReasonCode).HasColumnName("reason_code").HasMaxLength(64);

            // The proposed class's window — the same ComplexProperty shape as ScheduleSlot.TimeRange, but
            // non-nullable here (a request always names a proposed range).
            b.ComplexProperty(r => r.ProposedRange, tr =>
            {
                tr.Property(t => t.StartUtc).HasColumnName("proposed_start_utc");
                tr.Property(t => t.EndUtc).HasColumnName("proposed_end_utc");
            });

            // DEC-250 (#7423) — the proposed payment terms, carried onto the minted slot at Confirm. Enums as
            // strings, like ScheduleSlot.PaymentTerms.
            b.ComplexProperty(r => r.PaymentTerms, pt =>
            {
                pt.Property(x => x.Timing).HasColumnName("payment_timing").HasConversion<string>().HasMaxLength(16);
                pt.Property(x => x.TrialKind).HasColumnName("trial_kind").HasConversion<string>().HasMaxLength(16);
                pt.Property(x => x.TrialPercent).HasColumnName("trial_percent");
            });

            b.Ignore(r => r.DomainEvents);

            b.HasIndex(nameof(SlotHostingRequest.TenantId)).HasDatabaseName("ix_slot_hosting_requests_tenant_id");
            // The teacher's own cross-tenant list (ListForRequesterAsync) and the sweeper's due query
            // (Status + ResponseDeadlineUtc) are the two reads that do not lead with the tenant.
            b.HasIndex(nameof(SlotHostingRequest.RequesterActorId)).HasDatabaseName("ix_slot_hosting_requests_requester");
        });

        // DEC-255 D21-S3/S4 (#7427) — a host's request to a teacher to take over a class or the rest of a series. Tenant-owned by the studio; the asked
        // teacher is a platform actor that travels as a PlatformActorId, never a foreign key. Enums are STRINGS.
        builder.Entity<SubstitutionRequest>(b =>
        {
            b.ToTable("substitution_requests", "scheduling");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new SubstitutionRequestId(raw))
             .HasColumnName("id");
            b.Property(r => r.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(r => r.SlotId)
             .HasConversion(id => id.Value, raw => new ScheduleSlotId(raw))
             .HasColumnName("slot_id");
            b.Property(r => r.Scope).HasColumnName("scope").HasConversion<string>().HasMaxLength(16);
            b.Property(r => r.RecurrenceGroupId).HasColumnName("recurrence_group_id");
            b.Property(r => r.NewLeaderId)
             .HasConversion(id => id.Value, raw => new StudioInstructorId(raw))
             .HasColumnName("new_leader_id");
            b.Property(r => r.RequestedActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("requested_actor_id");
            b.Property(r => r.RequestedByActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("requested_by_actor_id");
            b.Property(r => r.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(16);
            b.Property(r => r.ResponseDeadlineUtc).HasColumnName("response_deadline_utc");
            b.Property(r => r.RequestedAt).HasColumnName("requested_at");
            b.Property(r => r.DecidedAt).HasColumnName("decided_at");
            // The teacher's answer and the expiry sweeper race for one Pending row (ADR-0029): the loser must retry against the winner's state, not overwrite it.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            b.Ignore(r => r.DomainEvents);

            b.HasIndex(nameof(SubstitutionRequest.TenantId)).HasDatabaseName("ix_substitution_requests_tenant_id");
            // The asked teacher's own cross-tenant list and the sweeper's due query (Status + ResponseDeadlineUtc) do not lead with the tenant.
            b.HasIndex(nameof(SubstitutionRequest.RequestedActorId)).HasDatabaseName("ix_substitution_requests_requested_actor");
            b.HasIndex(nameof(SubstitutionRequest.SlotId), nameof(SubstitutionRequest.Status)).HasDatabaseName("ix_substitution_requests_slot_status");
        });

        builder.Entity<StudioInstructor>(b =>
        {
            b.ToTable("studio_instructors", "scheduling");
            b.HasKey(i => i.Id);
            b.Property(i => i.Id)
             .HasConversion(id => id.Value, raw => new StudioInstructorId(raw))
             .HasColumnName("id");
            b.Property(i => i.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(i => i.DisplayName).HasColumnName("display_name").HasMaxLength(120);
            b.Property(i => i.LinkedActorId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new PlatformActorId(raw.Value) : (PlatformActorId?)null)
             .HasColumnName("linked_actor_id");
            b.Property(i => i.AvatarUrl).HasColumnName("avatar_url").HasMaxLength(2048);
            b.Property(i => i.Phone).HasColumnName("phone").HasMaxLength(32);
            b.Property(i => i.IsArchived).HasColumnName("is_archived").HasDefaultValue(false);
            b.Property(i => i.IsAnonymised).HasColumnName("is_anonymised").HasDefaultValue(false);
            b.Property(i => i.ShowOnPublicPage).HasColumnName("show_on_public_page").HasDefaultValue(false);

            b.Ignore(i => i.DomainEvents);

            b.HasIndex(nameof(StudioInstructor.TenantId)).HasDatabaseName("ix_studio_instructors_tenant_id");
        });

        builder.Entity<Hall>(b =>
        {
            b.ToTable("halls", "scheduling");
            b.HasKey(h => h.Id);
            b.Property(h => h.Id)
             .HasConversion(id => id.Value, raw => new HallId(raw))
             .HasColumnName("id");
            b.Property(h => h.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(h => h.Name).HasColumnName("name").HasMaxLength(120);
            b.Property(h => h.Capacity).HasColumnName("capacity");
            b.Property(h => h.Equipment).HasColumnName("equipment").HasMaxLength(500);
            b.Property(h => h.PhotoUrl).HasColumnName("photo_url").HasMaxLength(2048);
            b.Property(h => h.CreatedAtUtc).HasColumnName("created_at_utc");

            // #2530 — the practices this space welcomes. jsonb + a value comparer, mirroring
            // StudentProfile.DisciplinePreferences: a converted collection without a comparer is compared
            // by reference, so element-level edits are silently missed on save.
            var welcomed = b.Property(h => h.DisciplinesWelcomed)
             .HasColumnName("disciplines_welcomed")
             .HasColumnType("jsonb")
             .HasConversion(
                 list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                 json => DeserializeDisciplines(json))
             .HasDefaultValueSql("'[]'::jsonb");
            welcomed.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<string>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h2, s2) => HashCode.Combine(h2, s2.GetHashCode())),
                v => (IReadOnlyList<string>)v.ToList()));

            b.Ignore(h => h.DomainEvents);

            b.HasIndex(nameof(Hall.TenantId)).HasDatabaseName("ix_halls_tenant_id");
        });

        builder.Entity<PractitionerAvailability>(b =>
        {
            b.ToTable("practitioner_availabilities", "scheduling");
            b.HasKey(a => a.Id);
            b.Property(a => a.Id)
             .HasConversion(id => id.Value, raw => new PractitionerAvailabilityId(raw))
             .HasColumnName("id");
            // IPlatformOwned, not ITenantOwned — see PractitionerAvailability's own header comment.
            b.Property(a => a.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(a => a.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(a => a.UpdatedAtUtc).HasColumnName("updated_at_utc");

            // Whole-list jsonb, not OwnsMany — TimeRange is a `readonly record struct` (see the property's
            // own comment on PractitionerAvailability). Mirrors Hall.DisciplinesWelcomed's conversion shape.
            var ranges = b.Property(a => a.Ranges)
             .HasColumnName("ranges")
             .HasColumnType("jsonb")
             .HasConversion(
                 list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                 json => DeserializeRanges(json))
             .HasDefaultValueSql("'[]'::jsonb");
            ranges.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<TimeRange>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h2, r2) => HashCode.Combine(h2, r2.GetHashCode())),
                v => (IReadOnlyList<TimeRange>)v.ToList()));

            b.Ignore(a => a.DomainEvents);

            // One row per practitioner, across every tenant — no tenant-scoped index, cross-studio by design.
            b.HasIndex(nameof(PractitionerAvailability.ActorId))
             .IsUnique()
             .HasDatabaseName("ix_practitioner_availabilities_actor_id");
        });

        // DEC-377 / #8294 — a person's relation to an occurrence. A READ MODEL written only by the outbox handlers in Web and
        // rebuildable from the events. IPlatformOwned: no tenant column (the space is read from the slot).
        builder.Entity<PersonOccurrenceRelation>(b =>
        {
            b.ToTable("person_occurrence_relations", "scheduling");
            // Keyed by the pair, not a surrogate: a redelivered event must land on the one row.
            b.HasKey(r => new { r.ActorId, r.SlotId });
            b.Property(r => r.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(r => r.SlotId)
             .HasConversion(id => id.Value, raw => new ScheduleSlotId(raw))
             .HasColumnName("slot_id");
            // Persisted by number (OccurrenceRelationFlags is append-only, its values written out in the source).
            b.Property(r => r.Flags).HasConversion<int>().HasColumnName("flags");
            b.Property(r => r.StartUtc).HasColumnName("start_utc");
            b.Property(r => r.UpdatedAtUtc).HasColumnName("updated_at_utc");
            b.Ignore(r => r.IsEmpty);

            // «Календар» reads by person and period: one index serves it.
            b.HasIndex(nameof(PersonOccurrenceRelation.ActorId), nameof(PersonOccurrenceRelation.StartUtc))
             .HasDatabaseName("ix_person_occurrence_relations_actor_start");
            // Cancel, move and a change of leader read by occurrence.
            b.HasIndex(nameof(PersonOccurrenceRelation.SlotId))
             .HasDatabaseName("ix_person_occurrence_relations_slot_id");
        });

        // #4626 / DEC-098 — the local copy of Leasing's live grants. A PROJECTION: written only by the
        // outbox handler in Web, read only by slot creation, and owning no invariant of its own.
        builder.Entity<LeasedHostGrant>(b =>
        {
            b.ToTable("leased_host_grants", "scheduling");
            // Keyed by the LEASE, not a surrogate: the outbox delivers at least once, so a redelivered
            // activation must land on the one row rather than adding a second, and an ending must find
            // exactly what to remove.
            b.HasKey(g => g.HostLeaseId);
            b.Property(g => g.HostLeaseId).HasColumnName("host_lease_id");
            b.Property(g => g.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(g => g.GranteeActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("grantee_actor_id");
            b.Property(g => g.HallId)
             .HasConversion(id => id.HasValue ? id.Value.Value : (Guid?)null, raw => raw.HasValue ? new HallId(raw.Value) : (HallId?)null)
             .HasColumnName("hall_id");
            b.Property(g => g.RateKopecks).HasColumnName("rate_kopecks");
            b.Property(g => g.EffectiveFromUtc).HasColumnName("effective_from_utc");
            b.Property(g => g.EffectiveToUtc).HasColumnName("effective_to_utc");
            b.Property(g => g.ProjectedAtUtc).HasColumnName("projected_at_utc");
            b.Property(g => g.EndedAtUtc).HasColumnName("ended_at_utc");
            b.Property(g => g.ForRentalWindow).HasColumnName("for_rental_window");

            // The one query this table serves: "what does this actor hold at this venue".
            b.HasIndex(nameof(LeasedHostGrant.TenantId), nameof(LeasedHostGrant.GranteeActorId))
             .HasDatabaseName("ix_leased_host_grants_tenant_grantee");
        });
    }

    private static IReadOnlyList<TimeRange> DeserializeRanges(string json)
        => JsonSerializer.Deserialize<TimeRange[]>(json, (JsonSerializerOptions?)null) ?? [];

    private static IReadOnlyList<SlotPart> DeserializeParts(string json)
        => JsonSerializer.Deserialize<SlotPart[]>(json, (JsonSerializerOptions?)null) ?? [];

    private static IReadOnlyList<string> DeserializeDisciplines(string json)
        => JsonSerializer.Deserialize<string[]>(json, (JsonSerializerOptions?)null) ?? [];
}
