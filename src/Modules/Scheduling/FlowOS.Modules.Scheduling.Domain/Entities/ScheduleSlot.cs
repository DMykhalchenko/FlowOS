// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

// DEC-109 — sheds ITenantOwned: a venue-less (street/outdoor/pop-up, DEC-107) slot has no tenant at all.
// TenantId/HallId are now the (optional) VENUE; Owner (SlotOwner, unchanged, #4543) stays the entitlement
// and payment authority regardless of whether a venue exists. See TenantOwnershipCoverageTests.DeclaredExceptions.
public sealed class ScheduleSlot : IHasDomainEvents, INullableTenantOwned
{
    private readonly List<object> _domainEvents = [];

    public ScheduleSlotId Id { get; private set; }
    // DEC-109 — nullable: present iff a venue (hall) has been resolved against this slot. Null for a fully
    // venue-less, practitioner-owned slot (DEC-107). Distinct from Owner: a practitioner can already own a
    // slot (SlotOwner.Practitioner) INSIDE a studio's hall, so TenantId independently answers "whose
    // isolation/venue scope," not "whose money."
    public TenantId? TenantId { get; private set; }
    // DEC-094 rule 1 (#4543) — WHO owns this event, as opposed to WHERE it happens. TenantId stays the
    // isolation boundary and the venue; this is the party whose payment rail and whose subscription a
    // later slice of #4542 will read (rules 1 and 7). For every slot that existed before this field, and
    // for every one a studio creates, the two agree — the studio owns what happens in its own halls.
    public SlotOwner Owner { get; private set; }
    // DEC-249 item 6 (#7421) — WHO organises the class, as the teacher chose it (Self | OwnSpace |
    // HostStudio), stored next to Owner. The organiser IS the owner (ResolveOwner), so the two never
    // disagree; it is kept as well because OwnSpace and HostStudio both resolve to the same Studio owner and
    // only HostStudio is a hosting request (DEC-249 D21-K1). For every slot that predates this field the
    // organiser is derived from the owner (Studio → OwnSpace, Practitioner → Self) and the migration
    // backfills exactly that. Never travels in a domain event (keeps the outbox ordinal trap dormant —
    // SlotOrganizerKind.cs).
    public SlotOrganizer Organizer { get; private set; }

    // D21-O3 / DEC-249 — a teacher's DRAFT of a request to run a class in a foreign studio. It is this module's ordinary slot draft (no separate store of
    // wizard drafts exists), kept by the teacher alone: the OWNER stays the practitioner and there is no tenant, so no studio reader can reach it, while the
    // ORGANISER names the studio that will be asked. It is the one slot whose organiser and owner disagree, and that disagreement is what marks it: it can
    // never be opened for booking (a class in a foreign studio exists only once the studio confirms), and sending it files a SlotHostingRequest and consumes it.
    public bool IsHostingRequestDraft => Organizer.Kind == SlotOrganizerKind.HostStudio && Owner.Kind == SlotOwnerKind.Practitioner;

    // DEC-236 item 4 / DEC-238 item 8 (#7407) — «не в залі»: a renter's class (owned by a practitioner inside the landlord's tenant) that was moved online. It is a fact derived
    // from owner, format and the move, never a stored flag. The host's «Розклад» keeps the slot with the mark; the hall is free again and no public reader offers it.
    public bool IsNotInHall => Owner.Kind == SlotOwnerKind.Practitioner && Format == ClassFormat.Online && MovedOnlineAtUtc is not null;

    // What an anonymous schedule may list: not a by-invitation session (#6765), not one the host kept out of the public feed, and not a renter's class that left the hall.
    public bool IsListedPublicly => !ByInvitation && IncludeInPublicFeed && !IsNotInHall;
    // #7422 / DEC-249 D21-K1 — set only by CreateHostedClass: the visiting teacher who organised this class
    // in a FOREIGN studio (a hosting request they sent, the studio confirmed). Trust and "who leads" point at
    // the teacher, while Owner and Organizer (HostStudio) point at the studio that takes the payment (owner
    // decision 2026-10-20). Null for every other slot — a class organised by its own owner needs no separate
    // attribution. Never travels in a domain event.
    public PlatformActorId? OrganisingTeacherActorId { get; private set; }
    // DEC-250 (#7423) — the slot's payment terms: the timing (Prepay | OnSite) and the trial offer. Never
    // null (Default = OnSite + None, what every pre-#7423 slot behaved as). A studio slot's Timing is a
    // harmless unread default — the studio's PaymentTimingPolicy governs there (DEC-250 K3); the TrialOffer
    // is always authoritative. Set freely at creation, locked after the first booking (SetPaymentTerms). Read
    // fresh by Payments/Booking off the slot (#7424), never carried in a domain event.
    public PaymentTerms PaymentTerms { get; private set; } = PaymentTerms.Default;
    // D52-B1 / #10300 — «Скасувати, якщо мало записів»: two columns, both null (the rule is off — what every class before it behaved as) or both set. Read it
    // through MinBookings, which is the value object; the pair is stored flat so EF binds scalars. Never travels in a domain event.
    public int? MinBookingsCount { get; private set; }
    public int? MinBookingsHoursBefore { get; private set; }
    // D52-B1 (#10300) — the rule is checked ONCE, at its moment: set when the check was made (the class went on, or was cancelled) or when its moment had already
    // passed as the rule was set or the class opened (a class made after its own moment is not checked). Null = still to be checked.
    public DateTimeOffset? MinBookingsCheckedAtUtc { get; private set; }
    // #13155 (D52-X104) — «Нагадати»: the class's own minimum below which its leader and the space's hosts are reminded (LowAttendanceWarningSweeper) and nothing is cancelled. Null = no reminder.
    // A class has one of three rules — nothing, this reminder, or the cancel rule above — never two: ApplyLowAttendanceRule is the one door that sets them.
    public int? RemindBelowCount { get; private set; }
    public MinBookingsRule? MinBookings =>
        MinBookingsCount is { } count && MinBookingsHoursBefore is { } hours ? new MinBookingsRule(count, hours) : null;
    public string Title { get; private set; } = string.Empty;
    // #7306 — null only on a DRAFT that has not been given a time yet (the event wizard's «Чернетка», DEC-204): every
    // other state carries one, because OpenBooking refuses a slot without it. Read it through IsComplete / the
    // null-check, never with `!`, in any code that can meet a draft.
    public TimeRange? TimeRange { get; private set; }
    // #7306 — null on a draft until it is filled in, like TimeRange; required to open booking.
    public int? Capacity { get; private set; }

    // #7306 — for the readers of CLASSES (feeds, calendars, availability, the public listings): by the time a slot is
    // listed it has a time, because every list is cut by a window on it and a timeless draft is in none. This is the
    // typed refusal for the one that slips through: it fails with a key instead of printing a year-0001 date.
    // A reader that CAN be handed a draft by id checks TimeRange itself and says "not found" or shows it as a draft.
    public TimeRange ScheduledRange =>
        TimeRange ?? throw new InvalidOperationException("schedule.slot_has_no_time");
    // #7306 — true for a slot born through CreateDraft until it is first opened: its ScheduleCreated (and
    // SlotInstructorAssigned) has NOT been raised yet, because a draft is nobody's class — no calendar, no
    // rent charge, no announcement — and the facts those events carry do not exist until the invariants hold.
    // A slot created through Create announces itself at once (as before) and never has this set.
    public bool CreationPending { get; private set; }
    public ScheduleSlotStatus Status { get; private set; }
    // DEC-031: tenant-local FK to the studio instructor roster; null = no instructor assigned.
    public StudioInstructorId? InstructorId { get; private set; }

    // #13378 — kept so that a draft of a copy is, when opened, still not asked about the discipline and leader it carried over.
    public ScheduleSlotId? CopiedFrom { get; private set; }

    public void NoteCopiedFrom(ScheduleSlotId source) => CopiedFrom = source;
    // DEC-034: links this slot to its recurrence group; null = standalone slot.
    public Guid? RecurrenceGroupId { get; private set; }
    // #2534 — the SPACE this class is held in, when it has one. Required for a tenant-owned slot (a class
    // nobody can find their way to is not a class, #2530); null for a venue-less slot (DEC-107/DEC-109).
    // Capacity ≤ hall.Capacity (INV-SCH-HALL-001) is conditional on HallId.HasValue.
    public HallId? HallId { get; private set; }
    // #11695 — the rented hall a draft is meant for while it is not placed in it: a placed draft already belongs to the studio's venue, so «Чернетка» only remembers the choice and opening
    // the class takes the hall (OpenSlotForBooking, which asks the lease again). Two columns, null together.
    public Guid? PlannedHallStudioId { get; private set; }
    public HallId? PlannedHallId { get; private set; }
    public PlannedLeasedHall? PlannedLeasedHall =>
        PlannedHallStudioId is { } studio && PlannedHallId is { } hall ? new PlannedLeasedHall(new TenantId(studio), hall) : null;
    // DEC-109/#4952 — an optional GPS point for a street/outdoor/pop-up slot with no hall. Shared-kernel
    // VO (FlowOS.BuildingBlocks.Domain.Geo), the same one Practitioner's outdoor host facet (RES-003)
    // already uses for the same concept. Independent of the free-text `location` display string
    // ScheduleCreated/ScheduleUpdated already carry (#4409) — that string stays the display value for
    // both the hall case ("Studio Hall A") and the venue-less case (a typed address, or blank).
    public GeoCoordinates? GeoLocation { get; private set; }
    // #6538 — the typed address a venue-less slot was created with, kept so its edit surface can show it
    // read-only (the address is what booked participants travel to, so it is locked after save). Null
    // for a slot created without one, and for any slot predating this column.
    public string? Location { get; private set; }
    // Discipline taxonomy key (a plain slug carried from the Practitioner taxonomy by the Web host);
    // null = no discipline. Scheduling stores only the string — it never references Practitioner types.
    public string? Discipline { get; private set; }
    // DEC-229 item 3 (#7345) — the class as an ordered list of parts (discipline, leader, minutes) whose minutes add up to the
    // TimeRange. Empty is NOT "no parts": it is a class that was never given any (every slot before the column), and it reads
    // through EffectiveParts as the one part Discipline and InstructorId already describe. While the list is non-empty, part 0 IS
    // the slot's Discipline and InstructorId: the mutators below write the parts and the two legacy fields together.
    public IReadOnlyList<SlotPart> Parts { get; private set; } = [];

    // The class as parts for every reader: the stored list, or the one part a class given none is. A draft with no discipline or no time has no part yet.
    public IReadOnlyList<SlotPart> EffectiveParts =>
        Parts.Count > 0
            ? Parts
            : Discipline is { } discipline && TimeRange is { } range
                ? [new SlotPart(0, discipline, InstructorId, (int)Math.Round((range.EndUtc - range.StartUtc).TotalMinutes))]
                : [];
    // DEC-229 item 3 — the owner's bounds (2026-10-28): a class has at most six parts and no part is shorter than five minutes.
    public const int MaxParts = 6;

    // D49-D8 (DEC-353 item 7, #7669) — a compound class (yoga + sound healing) names at most two DIFFERENT disciplines across its parts; two parts of one discipline are still one.
    public const int MaxDisciplines = 2;
    public const int MinPartMinutes = 5;
    // Studio drop-in price for this class, in raw kopecks (the platform's Money storage convention);
    // null = no price set, 0 = free class. Money is used only at the Web boundary for UAH conversion.
    public long? PriceKopecks { get; private set; }
    // A longer class blurb (#2247); null = no description. Distinct from Title (short label).
    public string? Description { get; private set; }
    // #7476 / DEC-274 item 5 — what to bring, at most WhatToBringMaxLength characters; null = nothing to bring. Shown in the booked-class sheet and on the back of the pass, never on the lock screen.
    public const int WhatToBringMaxLength = 200;
    public string? WhatToBring { get; private set; }
    // #2095 — the class cover image, a media URL returned by FlowOS.Media.MediaUploadService (same
    // upload-then-store-URL shape as Hall.PhotoUrl); null = no image, rendered as the hero's empty state.
    public string? CoverImageUrl { get; private set; }
    // #3330 — the vocabulary the #3304 create form already offered but never stored. Class/Masterclass
    // differ only by presentation; Series must always agree with RecurrenceGroupId (see the guard in
    // Create/SetEventType) — the two are not independent facts about the same slot.
    public ScheduleEventType EventType { get; private set; }
    // TRC-ICAL-FEED-001 (#4403) — whether this class appears in the practitioner's/studio's public iCal
    // feed. Defaults true: a class is public unless the host opts it out (e.g. a private workshop).
    // Settable only via SetIncludeInPublicFeed — never a constructor parameter, so every existing
    // creation site keeps its default without having to state an opinion on a feed it may not even use.
    public bool IncludeInPublicFeed { get; private set; }
    // #6765 — the host named the one person this individual session is for. Such a slot is in no public
    // listing, no public feed and no studio announcement: that two named people meet is nobody else's
    // business. Decided at creation and only for an Individual slot (INV-SCH-007); an individual slot
    // without it is an ordinary open one-seat slot. Who the person is lives with their booking — Scheduling
    // holds no reference to them.
    public bool ByInvitation { get; private set; }

    // DEC-354 / D52-X10 (#7673) — the leader's own switch: a confidential class shows its names to the leader only. It is one of the inputs of ClassConfidentiality, never read alone.
    public bool Confidential { get; private set; }

    // D52-X10b (#7673, layer 8) — «confidential by default»: stamped by the host from what the class is (its discipline today, the leader's audiences from layer 9), and the leader cannot take it off. Together with the
    // switch it is what every reader asks, through IsConfidential; none reads either alone. Maintained by the creation and the edit, and by a one-time backfill.
    public bool ConfidentialByDefault { get; private set; }

    // «Для кого» (D49-D6, #7671): the audiences the class is for, catalogue keys in the catalogue's order; empty says nothing about who may come.
    public IReadOnlyList<string> Audiences { get; private set; } = [];

    // The ONE answer to «is this class confidential» (R4): the default OR the leader's switch. The stored default stands for the discipline default and, from layer 9, the audience default.
    public bool IsConfidential => ClassConfidentiality.IsConfidential(disciplineDefault: ConfidentialByDefault, audienceDefault: false, leaderSwitch: Confidential);
    // #6978 / DEC-163 — where the class is held. Fixed at creation (INV-SCH-011): changing it on a class
    // that may already have bookings changes what clients signed up for, so a host cancels and recreates.
    public ClassFormat Format { get; private set; }
    // #6978 — present iff Format is Online (INV-SCH-008/009). Never travels in an event, a shared DTO or a
    // log line; the only readers are the host's edit read and the guarded join-link query.
    public MeetingLink? MeetingLink { get; private set; }

    // DEC-236 item 5 / #7385 — set by MoveOnline, null on a class that was online from the start (or never moved). A booking made BEFORE this
    // instant was made for a hall; one made after knew. Booking cannot see this module, so the caller reads it here and hands it over.
    public DateTimeOffset? MovedOnlineAtUtc { get; private set; }
    // DEC-255 D21-S6 (#7427) — who was FIRST assigned to lead, kept by ReplaceLeader and never overwritten by a later replacement (as OriginalStart is for the
    // time). Null on a class whose leader was never replaced. InstructorId stays the ACTUAL leader: presence, the trust signal and mastery go to it.
    public StudioInstructorId? OriginalLeaderId { get; private set; }
    // DEC-255 D21-S5/K10 (#7427) — when the leader was LAST replaced; null on a class whose leader never was. A booking made BEFORE this instant was made for another leader and may be
    // cancelled free (the family «заняття змінено хостом», like MovedOnlineAtUtc). Booking cannot see this module, so the caller reads it here and hands it over.
    public DateTimeOffset? LeaderReplacedAtUtc { get; private set; }
    // DEC-255 D21-S1 (#10431) — when the leader said she cannot come, until the host puts someone else in (ReplaceLeader clears it) or the class is cancelled. The leader reads it back
    // («you told the space»), the host's «Марія не зможе → Замінити» item is opened from the event it raised. Null while nobody reported.
    public DateTimeOffset? LeaderCannotComeAtUtc { get; private set; }
    // The feed's «заміна» mark: the class is led by someone other than who was first assigned.
    public bool LeaderReplaced => OriginalLeaderId is { } original && InstructorId != original;
    // #7307 (DEC-201 D13-R5) — the start the attendees were FIRST told, kept when a BookingOpen slot's time first changes
    // and never overwritten by a later move: «Перенесено на …» strikes through the time people had, not the previous hop.
    // Null on a slot that was never moved, and on a Draft, whose edits tell nobody anything.
    public DateTimeOffset? OriginalStart { get; private set; }
    // #7309 — when a Paused class is promised to go on; null unless the class is Paused or is in an Alarm that began over a pause (#7347: the
    // promise is kept through the alarm, and its being set is how EndAlarm knows to give the pause back). A promise shown to people, not a timer.
    public DateTimeOffset? ResumeAtUtc { get; private set; }
    // #7347 — when the current alarm began; null in every other status. Kept so a threshold can be measured from it.
    public DateTimeOffset? AlarmSinceUtc { get; private set; }
    // #10148 (DEC-pending, owner 11.11) — the moment this class was PUBLISHED: first opened for booking, i.e. when it became visible and bookable. Written ONCE by OpenBooking and never
    // changed afterwards (a resume, a move or an edit does not touch it — updated_at is not this); null for a class opened before the field existed (nothing is filled backwards) and for a draft.
    // The public schedule's Event markup says it as Offer.validFrom.
    public DateTimeOffset? BookingOpenedAtUtc { get; private set; }
    // TRC-ICAL-FEED-001 (#4405) — the iCal feed's LAST-MODIFIED/SEQUENCE fields need a per-slot change
    // marker that nothing on this aggregate previously tracked. Stamped by every mutator via Touch();
    // not a domain command in its own right, so it carries no dedicated event.
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Sequence { get; private set; }

    // #6978 — a confirmed participant sees the link from UnlockLead before the start until Grace after the
    // end. Named constants rather than settings: the owner ratified the values (DEC-163), and a value read
    // from configuration would make "when does the link open" differ between hosts.
    public static readonly TimeSpan MeetingLinkUnlockLead = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan MeetingLinkGrace = TimeSpan.FromHours(2);

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private ScheduleSlot() { }

    private ScheduleSlot(
        ScheduleSlotId id,
        TenantId? tenantId,
        SlotOwner owner,
        SlotOrganizer organizer,
        string title,
        TimeRange? timeRange,
        int? capacity,
        StudioInstructorId? instructorId,
        Guid? recurrenceGroupId,
        HallId? hallId,
        string? discipline,
        long? priceKopecks,
        string? description,
        string? coverImageUrl,
        ScheduleEventType eventType,
        GeoCoordinates? geoLocation,
        string? location,
        bool byInvitation,
        ClassFormat format,
        MeetingLink? meetingLink,
        PaymentTerms paymentTerms)
    {
        Id = id;
        TenantId = tenantId;
        Owner = owner;
        Organizer = organizer;
        PaymentTerms = paymentTerms;
        Title = title;
        TimeRange = timeRange;
        Capacity = capacity;
        Status = ScheduleSlotStatus.Draft;
        InstructorId = instructorId;
        RecurrenceGroupId = recurrenceGroupId;
        HallId = hallId;
        GeoLocation = geoLocation;
        Location = location;
        Discipline = discipline;
        PriceKopecks = priceKopecks;
        Description = description;
        CoverImageUrl = coverImageUrl;
        EventType = eventType;
        IncludeInPublicFeed = true;
        ByInvitation = byInvitation;
        Format = format;
        MeetingLink = meetingLink;
        UpdatedAt = DateTimeOffset.UtcNow;
        Sequence = 0;
    }

    private void Touch(DateTimeOffset? nowUtc = null)
    {
        UpdatedAt = nowUtc ?? DateTimeOffset.UtcNow;
        Sequence++;
    }

    // #2507 — the discipline is REQUIRED, and it is a domain rule, not form validation: a class without
    // a practice is nobody's class. Since #2500 the student's disciplines hard-filter discovery, so an
    // untagged slot appears in no feed at all — it exists for no one, and the teacher who created it is
    // never told. It was optional until now, and 73 of 76 open slots had no discipline: the defect was
    // invisible only because discovery ignored disciplines entirely. Required positionally (not by a
    // guard clause on an optional parameter) so the compiler names every creation path — including the
    // recurring-series one, which would otherwise keep minting untagged slots and only fail at runtime.
    // #2534 — the class also has a PLACE, and it is required for the same reason the discipline is: a
    // class nobody can find their way to is not a class. Every studio has a space by default (the studio
    // IS a space until its owner says otherwise), so the rule never locks out a first-run host.
    // #3351 — a live create must never mint a slot that has already "happened": every other door onto
    // this aggregate (IsBookableAt, Booking.Create, WaitlistEntry.Join) refuses an already-started class,
    // and Create was the one place that did not, so it produced objects the rest of the system then
    // refused to work with. Owner ruling 2026-07-28: this supersedes #2836's create-side backdating —
    // a past-started class cannot take registrations, so creating one AS A CLASS is meaningless. Recording
    // a class that already happened is a different, attendance-side concern and does not go through here
    // (see CreateHistoricalFixture for the one remaining legitimate producer of a past-started slot).
    public static ScheduleSlot Create(
        TenantId? tenantId,
        string title,
        TimeRange timeRange,
        int capacity,
        string discipline,
        HallId? hallId,
        StudioInstructorId? instructorId = null,
        Guid? recurrenceGroupId = null,
        int? hallCapacity = null,
        long? priceKopecks = null,
        string? description = null,
        string? coverImageUrl = null,
        ScheduleEventType eventType = ScheduleEventType.Class,
        // TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4409) — the display string ScheduleCreated carries as
        // Location. Optional (not threaded through the ~90 existing call sites that predate this field):
        // the caller who resolved a Hall already knows its name (CreateScheduleSlotHandler does), and a
        // caller with none falls back to "Online", matching the iCal feed's own no-location convention.
        string? location = null,
        // DEC-094 rule 1 (#4543) — who owns the event. Null is not "unowned": it resolves to
        // SlotOwner.Studio(tenantId), which is the true owner of every slot this repository has ever
        // created and the same value the migration backfills. It is optional rather than positional-
        // required (the shape #2507 argued for in this module) because that rule earns its cost when the
        // default is WRONG for everyone — an untagged discipline was. This default is right for every
        // caller that exists, and the only caller for which it would be wrong is the practitioner-created
        // slot of rule 2, which does not exist yet and will be written against this parameter.
        SlotOwner? ownedBy = null,
        // DEC-249 item 6 (#7421) — WHO organises the class (Self | OwnSpace | HostStudio). When given it is
        // authoritative: the owner is the organiser's (ResolveOwner), and a supplied `ownedBy` must agree.
        // When null the organiser is derived from the resolved owner, so every pre-#7421 caller is unchanged.
        SlotOrganizer? organisedBy = null,
        // DEC-109/#4952 — the optional GPS point for a venue-less slot. Independent of `location` (the
        // display string) — see the GeoLocation property comment.
        GeoCoordinates? geoLocation = null,
        bool byInvitation = false,
        // #6978 — Online needs a link and no venue; the Pro gate is the Application handler's, not ours.
        ClassFormat format = ClassFormat.InPerson,
        string? meetingLink = null,
        // DEC-250 (#7423) — the slot's payment terms. Last in the list so the many positional callers of
        // Create are unaffected; null resolves to PaymentTerms.Default (today's behaviour) in CreateCore.
        PaymentTerms? paymentTerms = null,
        // DEC-229 item 3 (#7345) — the class as parts. Null = a class with no parts given (reads as one part). When given, part 0
        // must name the same discipline and leader as `discipline` / `instructorId` (the two are one fact, not two).
        IReadOnlyList<SlotPart>? parts = null,
        // DEC-406 (#10259) — the id the class is born with, when something outside already named it: the Google event of a Meet class is made BEFORE the class and carries this id, so a second insert under it is refused.
        ScheduleSlotId? slotId = null)
    {
        if (timeRange.StartUtc <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("schedule.slot_start_in_past");

        return CreateCore(tenantId, title, timeRange, capacity, discipline, hallId, instructorId, recurrenceGroupId, hallCapacity, priceKopecks, description, coverImageUrl, eventType, location, ownedBy, organisedBy, geoLocation, byInvitation, format, meetingLink, paymentTerms, parts: parts, slotId: slotId);
    }

    // #7422 / DEC-249 D21-K1 — the ONE producer of a HostStudio-organised slot. Every other mint door refuses a
    // HostStudio organiser (ResolveOwnership → schedule.hosting_request_required), because a class in a foreign
    // studio is a request the studio confirms, not a slot created up front. This door is reached ONLY from
    // ConfirmSlotHostingRequestHandler, when the studio has confirmed the request: the studio is the owner and
    // payment recipient (SlotOwner.Studio / SlotOrganizer.HostStudio), while the visiting teacher is recorded on
    // OrganisingTeacherActorId for trust and "who leads". The studio assigns its own hall at this point (owner
    // decision 2026-10-20), so hallId is supplied here, not by the teacher. Like Create, it builds a Draft slot
    // that has announced itself (ScheduleCreated); the caller opens booking (OpenBooking) in the same unit of work.
    public static ScheduleSlot CreateHostedClass(
        TenantId studioTenant,
        PlatformActorId teacherActor,
        string title,
        TimeRange timeRange,
        int capacity,
        string discipline,
        HallId? hallId,
        int? hallCapacity,
        long? priceKopecks,
        string? description,
        string? coverImageUrl,
        ScheduleEventType eventType,
        string? location,
        bool byInvitation,
        ClassFormat format,
        string? meetingLink,
        PaymentTerms paymentTerms,
        DateTimeOffset now)
    {
        if (teacherActor.Value == Guid.Empty)
            throw new InvalidOperationException("schedule.hosted_class_teacher_required");

        if (timeRange.StartUtc <= now)
            throw new InvalidOperationException("schedule.slot_start_in_past");

        var slot = CreateCore(
            studioTenant, title, timeRange, capacity, discipline, hallId,
            instructorId: null, recurrenceGroupId: null, hallCapacity: hallCapacity, priceKopecks: priceKopecks,
            description: description, coverImageUrl: coverImageUrl, eventType: eventType, location: location,
            ownedBy: SlotOwner.Studio(studioTenant), organisedBy: SlotOrganizer.HostStudio(studioTenant),
            geoLocation: null, byInvitation: byInvitation, format: format, meetingLink: meetingLink,
            paymentTerms: paymentTerms, allowHostStudioOrganiser: true);

        slot.OrganisingTeacherActorId = teacherActor;
        return slot;
    }

    // #3351 — the one door deliberately left open for a past start: NOT a live user-facing create, and
    // never reachable from the admin form. Its only legitimate callers are infrastructure that must
    // reconstruct or seed a slot representing a class that already happened (demo/attendance fixtures,
    // e.g. DemoTeacherRegularCycleScenario's "conducted yesterday" seed) — named for exactly that, so it
    // is never mistaken for a second live-create path the way the pre-#2836 gap was.
    public static ScheduleSlot CreateHistoricalFixture(
        TenantId? tenantId,
        string title,
        TimeRange timeRange,
        int capacity,
        string discipline,
        HallId? hallId,
        StudioInstructorId? instructorId = null,
        Guid? recurrenceGroupId = null,
        int? hallCapacity = null,
        long? priceKopecks = null,
        string? description = null,
        string? coverImageUrl = null,
        ScheduleEventType eventType = ScheduleEventType.Class,
        string? location = null,
        SlotOwner? ownedBy = null,
        GeoCoordinates? geoLocation = null,
        // #6978 / DEC-163 slice 5b — MaterialiseSlots is this door's caller, and an online template's
        // occurrences are online. The flag is the same pair Create takes; nothing else passes it here.
        ClassFormat format = ClassFormat.InPerson,
        string? meetingLink = null,
        // DEC-229 item 3 (#7345) — a seed producer of a class of several parts that already happened; null = no parts given.
        IReadOnlyList<SlotPart>? parts = null)
        // #7421/#7423 — a historical fixture names no organiser (derived from the owner) and carries the
        // default terms (OnSite + None); no seed producer sets either.
        => CreateCore(tenantId, title, timeRange, capacity, discipline, hallId, instructorId, recurrenceGroupId, hallCapacity, priceKopecks, description, coverImageUrl, eventType, location, ownedBy, organisedBy: null, geoLocation, byInvitation: false, format, meetingLink, paymentTerms: null, parts: parts, requirePlace: false);

    private static ScheduleSlot CreateCore(
        TenantId? tenantId,
        string title,
        TimeRange timeRange,
        int capacity,
        string discipline,
        HallId? hallId,
        StudioInstructorId? instructorId,
        Guid? recurrenceGroupId,
        int? hallCapacity,
        long? priceKopecks,
        string? description,
        string? coverImageUrl,
        ScheduleEventType eventType,
        string? location,
        SlotOwner? ownedBy,
        SlotOrganizer? organisedBy,
        GeoCoordinates? geoLocation,
        bool byInvitation,
        ClassFormat format,
        string? meetingLink,
        PaymentTerms? paymentTerms,
        bool allowHostStudioOrganiser = false,
        IReadOnlyList<SlotPart>? parts = null,
        bool requirePlace = true,
        ScheduleSlotId? slotId = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new InvalidOperationException("schedule.slot_title_required");

        if (string.IsNullOrWhiteSpace(discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (title.Length > 120)
            throw new InvalidOperationException("schedule.slot_title_too_long");

        if (!timeRange.IsValid())
            throw new InvalidOperationException("schedule.slot_invalid_time_range");

        if (capacity <= 0)
            throw new InvalidOperationException("schedule.capacity_invalid");

        // INV-SCH-HALL-001, now conditional (DEC-109): a venue-less slot has no hall to bound capacity by.
        if (hallCapacity.HasValue && capacity > hallCapacity.Value)
            throw new InvalidOperationException("schedule.slot_capacity_exceeds_hall");

        if (priceKopecks < 0)
            throw new InvalidOperationException("schedule.price_negative");

        // DEC-109 — a hall is always a tenant's own row; naming one without the tenant that owns it is
        // meaningless. The reverse is legal: a studio hosting its own off-site event keeps its TenantId
        // with no HallId. Implication, not equivalence — deliberately, so that case stays open.
        if (hallId.HasValue && !tenantId.HasValue)
            throw new InvalidOperationException("schedule.hall_requires_tenant");

        // #3330 — Series must always agree with RecurrenceGroupId; the two are not independent facts
        // about the same slot, so a caller cannot claim one without the other.
        EnsureEventTypeAgreesWithRecurrence(eventType, recurrenceGroupId);
        EnsureIndividualHasOneSeat(eventType, capacity);

        // INV-SCH-007
        if (byInvitation && eventType != ScheduleEventType.Individual)
            throw new InvalidOperationException("schedule.by_invitation_requires_individual");

        var link = ResolveMeetingLink(format, meetingLink, hallId, location, geoLocation);

        var normalizedDiscipline = discipline.Trim();
        var normalizedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

        if (normalizedDescription is { Length: > 2000 })
            throw new InvalidOperationException("schedule.slot_description_too_long");

        var normalizedCoverImageUrl = string.IsNullOrWhiteSpace(coverImageUrl) ? null : coverImageUrl.Trim();

        var resolvedParts = ResolveParts(parts, normalizedDiscipline, instructorId, timeRange);

        var resolvedLocation = string.IsNullOrWhiteSpace(location) ? "Online" : location.Trim();

        // DEC-094 rule 1 (#4543) — ownership is decided HERE, on the one path every slot passes through,
        // so no creation path can produce an unowned slot. A caller that says nothing owns it through its
        // tenant; a caller that hands over a default(SlotOwner) is refused rather than silently
        // tenant-owned, because that is a caller who meant to name an owner and lost it.
        // DEC-109 — a tenant-less slot has no "the studio" default: ownedBy becomes REQUIRED, and must
        // name a practitioner (a Studio-kind owner is meaningless with no tenant to name).
        var (resolvedOwner, resolvedOrganizer) = ResolveOwnership(tenantId, ownedBy, organisedBy, allowHostStudioOrganiser);

        // #7423 — null means "the default terms" (OnSite + None), today's behaviour; a provided value is
        // re-validated so a malformed TrialOffer is refused at creation, not stored.
        var resolvedTerms = paymentTerms ?? PaymentTerms.Default;
        resolvedTerms.EnsureValid();
        EnsureDiscountMatchesPrice(priceKopecks, resolvedTerms);

        // INV-SCH-020 — requirePlace is false only for CreateHistoricalFixture (seed data predating the rule).
        if (requirePlace)
            EnsureInPersonHasPlace(tenantId, format, geoLocation, location);

        var slot = new ScheduleSlot(slotId ?? ScheduleSlotId.New(), tenantId, resolvedOwner, resolvedOrganizer, title.Trim(), timeRange, capacity, instructorId, recurrenceGroupId, hallId, normalizedDiscipline, priceKopecks, normalizedDescription, normalizedCoverImageUrl, eventType, geoLocation, string.IsNullOrWhiteSpace(location) ? null : location.Trim(), byInvitation, format, link, resolvedTerms);
        slot.Parts = resolvedParts;
        slot.AddDomainEvent(new ScheduleCreated(
            tenantId, slot.Id, DateTimeOffset.UtcNow, capacity, title, timeRange.StartUtc, timeRange.EndUtc, resolvedLocation, hallId?.Value, resolvedOwner, format, Parts: slot.EffectiveParts));

        if (instructorId.HasValue)
            slot.AddDomainEvent(new SlotInstructorAssigned(tenantId, slot.Id, instructorId.Value, DateTimeOffset.UtcNow));

        return slot;
    }

    // DEC-229 item 3 (#7345) — null is "no parts given". A given list is the whole class: at least one part, the places 0..N-1 in
    // order, every part a practice and a positive number of minutes, and the minutes add up to the slot's time exactly. Part 0 names
    // the slot's own discipline and leader — the legacy fields are that part, so a list that disagrees is a caller who lost one.
    // That the discipline is in the taxonomy and the leader is on the roster are facts this aggregate cannot see; the handler checks them.
    private static IReadOnlyList<SlotPart> ResolveParts(IReadOnlyList<SlotPart>? parts, string discipline, StudioInstructorId? instructorId, TimeRange timeRange)
    {
        if (parts is null)
            return [];

        if (parts.Count == 0)
            throw new InvalidOperationException("schedule.parts_required");

        if (parts.Count > MaxParts)
            throw new InvalidOperationException("schedule.parts_too_many");

        var resolved = new List<SlotPart>(parts.Count);
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];

            if (part.Order != i)
                throw new InvalidOperationException("schedule.part_order_invalid");

            if (string.IsNullOrWhiteSpace(part.Discipline))
                throw new InvalidOperationException("schedule.part_discipline_required");

            if (part.Minutes <= 0)
                throw new InvalidOperationException("schedule.part_duration_invalid");

            if (part.Minutes < MinPartMinutes)
                throw new InvalidOperationException("schedule.part_too_short");

            resolved.Add(part with { Discipline = part.Discipline.Trim() });
        }

        if (TimeSpan.FromMinutes(resolved.Sum(p => (long)p.Minutes)) != timeRange.EndUtc - timeRange.StartUtc)
            throw new InvalidOperationException("schedule.parts_duration_mismatch");

        if (resolved[0].Discipline != discipline || resolved[0].LeaderId != instructorId)
            throw new InvalidOperationException("schedule.parts_disagree_with_slot");

        EnsureDisciplineCap(resolved);

        return resolved;
    }

    private static void EnsureDisciplineCap(IEnumerable<SlotPart> parts)
    {
        if (parts.Select(p => p.Discipline).Distinct().Count() > MaxDisciplines)
            throw new InvalidOperationException("schedule.too_many_disciplines");
    }

    // Owner 2026-10-28 (DEC-229 item 3): naming a leader fills EVERY part that has none; a part that already has one is left alone. Part 0's leader is the slot's
    // InstructorId, so the two stay one fact. Returns false when no part was without a leader — nothing to fill, nothing changed.
    private bool FillLeaderlessParts(StudioInstructorId leader)
    {
        if (Parts.All(p => p.LeaderId.HasValue))
            return false;

        Parts = [.. Parts.Select(p => p.LeaderId.HasValue ? p : p with { LeaderId = leader })];
        InstructorId = Parts[0].LeaderId;
        return true;
    }

    // #7306 / DEC-204 item 7 — the event wizard's «Чернетка» key exists on every step, including the first, where
    // only the organiser and the title are known. Create refuses that (it validates the whole class and rejects a
    // start in the past), so a draft is born here with the MINIMUM — owner and title — and everything else
    // optional. The full invariants of Create are enforced when booking is opened (OpenBooking), not here; what a
    // draft does enforce is the part that is true of it already: the title, the ownership rules (a tenant-less
    // draft needs a practitioner owner, an owner must agree with the tenant), a hall only with a tenant, and
    // every optional field that IS given must be valid on its own. No separate store of wizard drafts exists —
    // this is the Draft status that was always there, no longer forced to be complete.
    //
    // It raises no event: ScheduleCreated carries a start and a capacity that do not exist yet, and its
    // consumers (the calendar, the rent charge, the announcement) would act on a class nobody has published.
    // CreationPending marks the slot so OpenBooking raises it, with the real facts, when the draft opens.
    public static ScheduleSlot CreateDraft(
        TenantId? tenantId,
        string title,
        SlotOwner? ownedBy = null,
        TimeRange? timeRange = null,
        int? capacity = null,
        string? discipline = null,
        HallId? hallId = null,
        StudioInstructorId? instructorId = null,
        long? priceKopecks = null,
        string? description = null,
        ClassFormat format = ClassFormat.InPerson,
        string? meetingLink = null,
        // DEC-249 item 6 (#7421) — the organiser is chosen at step 1, so it is known on the first draft. Same
        // rule as Create: authoritative when given (HostStudio refused), derived from the owner otherwise.
        SlotOrganizer? organisedBy = null,
        // DEC-250 (#7423) — the terms are chosen at wizard step 4, so a draft may carry them; null resolves to
        // PaymentTerms.Default. Both are last in the list so the positional callers of CreateDraft are unaffected.
        PaymentTerms? paymentTerms = null,
        // #8531 — an occurrence of a drafted series: the group every occurrence shares, which makes the draft a Series (the aggregate's own guard refuses either without the other).
        Guid? recurrenceGroupId = null,
        // DEC-406 (#10259) — see Create: the id the class is born with when its Google event was made first.
        ScheduleSlotId? slotId = null,
        // #7669 — the parts a draft of a timed class already holds; their minutes add up to the time, so a draft with no time cannot have them.
        IReadOnlyList<SlotPart>? parts = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new InvalidOperationException("schedule.slot_title_required");

        if (title.Length > 120)
            throw new InvalidOperationException("schedule.slot_title_too_long");

        // #7860 — the format is fixed at creation (INV-SCH-011), so an online wizard's draft must be BORN online. The
        // room link is the venue (INV-SCH-010): an online draft names no hall. Unlike Create, the link itself may not
        // exist yet — it is given later (SetMeetingLink) and required when booking is opened.
        if (format == ClassFormat.Online && hallId.HasValue)
            throw new InvalidOperationException("schedule.online_class_has_no_venue");

        if (!format.HasOnlinePart() && !string.IsNullOrWhiteSpace(meetingLink))
            throw new InvalidOperationException("schedule.meeting_link_requires_online");

        if (timeRange is { } given && !given.IsValid())
            throw new InvalidOperationException("schedule.slot_invalid_time_range");

        if (capacity is <= 0)
            throw new InvalidOperationException("schedule.capacity_invalid");

        if (priceKopecks < 0)
            throw new InvalidOperationException("schedule.price_negative");

        if (hallId.HasValue && !tenantId.HasValue)
            throw new InvalidOperationException("schedule.hall_requires_tenant");

        var (resolvedOwner, resolvedOrganizer) = ResolveOwnership(tenantId, ownedBy, organisedBy);

        var resolvedTerms = paymentTerms ?? PaymentTerms.Default;
        resolvedTerms.EnsureValid();

        var normalizedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (normalizedDescription is { Length: > 2000 })
            throw new InvalidOperationException("schedule.slot_description_too_long");

        var slot = new ScheduleSlot(
            slotId ?? ScheduleSlotId.New(), tenantId, resolvedOwner, resolvedOrganizer, title.Trim(), timeRange, capacity, instructorId,
            recurrenceGroupId, hallId, string.IsNullOrWhiteSpace(discipline) ? null : discipline.Trim(),
            priceKopecks, normalizedDescription, coverImageUrl: null, recurrenceGroupId is null ? ScheduleEventType.Class : ScheduleEventType.Series, geoLocation: null,
            location: null, byInvitation: false, format,
            string.IsNullOrWhiteSpace(meetingLink) ? null : FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(meetingLink),
            resolvedTerms)
        {
            CreationPending = true,
        };

        if (parts is not null)
            slot.Parts = ResolveParts(
                parts, slot.Discipline ?? string.Empty, instructorId,
                timeRange ?? throw new InvalidOperationException("schedule.slot_invalid_time_range"));

        return slot;
    }

    // D21-O3 — the teacher's «Чернетка» of a request to a FOREIGN studio (board EventOrgReq). The same draft CreateDraft makes — the title is the only
    // required field, the rest is validated when given — owned by the teacher personally and tenant-less, with the asked studio as its organiser. No hall
    // (the confirming studio assigns its own, owner decision 2026-10-20) and no instructor (a teacher never names a foreign studio's roster); it raises
    // nothing, so the studio is told only when the request is SENT. Whether this teacher may ask this studio (an Active StudioCollaboration and a linked
    // instructor, DEC-254) is the caller's: Scheduling cannot see those relations, so it is checked when the request is sent, not here.
    public static ScheduleSlot CreateHostingRequestDraft(
        PlatformActorId teacher,
        TenantId hostStudio,
        string title,
        TimeRange? timeRange = null,
        int? capacity = null,
        string? discipline = null,
        long? priceKopecks = null,
        string? description = null,
        ClassFormat format = ClassFormat.InPerson,
        string? meetingLink = null,
        PaymentTerms? paymentTerms = null)
    {
        if (teacher.Value == Guid.Empty)
            throw new InvalidOperationException("slot_hosting.requester_required");

        if (hostStudio.Value == Guid.Empty)
            throw new InvalidOperationException("schedule.slot_organiser_required");

        var slot = CreateDraft(
            tenantId: null, title, ownedBy: SlotOwner.Practitioner(teacher), timeRange, capacity, discipline,
            hallId: null, instructorId: null, priceKopecks, description, format, meetingLink,
            organisedBy: SlotOrganizer.Self(teacher), paymentTerms);

        slot.Organizer = SlotOrganizer.HostStudio(hostStudio);
        return slot;
    }

    // #8266 c — the teacher reopens her «Чернетка» of a request and saves it again: the content is replaced in place, so the draft keeps its id, its owner and the studio asked. The
    // same field rules CreateDraft applies, because a draft must never hold a value the door that made it would have refused. Raises nothing (DEC-373 item 2) and never opens for booking
    // (item 3): the owner, the organiser and the status are not parameters. Changing the studio is a new draft, not a revision.
    public void ReviseHostingRequestDraft(
        string title,
        TimeRange? timeRange,
        int? capacity,
        string? discipline,
        long? priceKopecks,
        string? description,
        ClassFormat format,
        string? meetingLink,
        PaymentTerms? paymentTerms)
    {
        // The same test the author's list applies (GetMyHostingRequests): a row the calendar shows as her draft must be one she can reopen. CreationPending is not asked — a request draft never
        // opens (OpenBooking refuses it), so it is always pending, except in rows a seed wrote.
        if (!IsHostingRequestDraft || Status != ScheduleSlotStatus.Draft)
            throw new InvalidOperationException("schedule.slot_not_a_hosting_request_draft");

        EnsureFormatUnchanged(format);

        if (string.IsNullOrWhiteSpace(title))
            throw new InvalidOperationException("schedule.slot_title_required");

        if (title.Length > 120)
            throw new InvalidOperationException("schedule.slot_title_too_long");

        if (!format.HasOnlinePart() && !string.IsNullOrWhiteSpace(meetingLink))
            throw new InvalidOperationException("schedule.meeting_link_requires_online");

        if (timeRange is { } given && !given.IsValid())
            throw new InvalidOperationException("schedule.slot_invalid_time_range");

        if (capacity is <= 0)
            throw new InvalidOperationException("schedule.capacity_invalid");

        if (priceKopecks < 0)
            throw new InvalidOperationException("schedule.price_negative");

        // Terms are never absent on a slot, so null here means «not given», not «reset»: the ones the draft already holds stay.
        var resolvedTerms = paymentTerms ?? PaymentTerms;
        resolvedTerms.EnsureValid();

        var normalizedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (normalizedDescription is { Length: > 2000 })
            throw new InvalidOperationException("schedule.slot_description_too_long");

        Title = title.Trim();
        TimeRange = timeRange;
        Capacity = capacity;
        Discipline = string.IsNullOrWhiteSpace(discipline) ? null : discipline.Trim();
        PriceKopecks = priceKopecks;
        Description = normalizedDescription;
        MeetingLink = string.IsNullOrWhiteSpace(meetingLink) ? null : FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(meetingLink);
        PaymentTerms = resolvedTerms;
        Touch();
    }

    // DEC-094 rule 1 / DEC-109 / DEC-249 item 6 — the ownership rules, shared by every door that mints a slot
    // (Create, the historical fixture, CreateDraft), now resolving BOTH the owner and the organiser so a
    // draft cannot be born with a pairing Create would have refused.
    //
    // When an organiser is given it is authoritative (the teacher's D21-O2 choice): the owner is its
    // ResolveOwner, and a separately supplied owner must agree. HostStudio is refused here — a class
    // organised BY a foreign studio is a hosting request with its own confirmation lifecycle
    // (SlotHostingRequest, DEC-249 D21-K1), not a slot minted at this door; #7421 is the organiser value, not
    // that lifecycle. When no organiser is given the owner is resolved exactly as before and the organiser is
    // derived from it, so every pre-#7421 caller and the migration backfill agree (Studio → OwnSpace,
    // Practitioner → Self).
    private static (SlotOwner Owner, SlotOrganizer Organizer) ResolveOwnership(
        TenantId? tenantId, SlotOwner? ownedBy, SlotOrganizer? organisedBy, bool allowHostStudioOrganiser = false)
    {
        SlotOwner resolvedOwner;
        SlotOrganizer resolvedOrganizer;

        if (organisedBy is { } organiser)
        {
            if (organiser.IsUnassigned)
                throw new InvalidOperationException("schedule.slot_organiser_required");

            // HostStudio is refused at every ordinary mint door — a class organised BY a foreign studio is a
            // hosting request with its own confirmation lifecycle (SlotHostingRequest, DEC-249 D21-K1), not a
            // slot created here. CreateHostedClass IS that lifecycle's one producer and passes the flag; #7422.
            if (organiser.Kind == SlotOrganizerKind.HostStudio && !allowHostStudioOrganiser)
                throw new InvalidOperationException("schedule.hosting_request_required");

            resolvedOwner = organiser.ResolveOwner();

            if (ownedBy is { } stated && stated != resolvedOwner)
                throw new InvalidOperationException("schedule.organiser_owner_mismatch");

            resolvedOrganizer = organiser;
        }
        else
        {
            resolvedOwner = ResolveOwnerUnorganised(tenantId, ownedBy);
            resolvedOrganizer = DeriveOrganizer(resolvedOwner);
        }

        if (resolvedOwner.IsUnowned)
            throw new InvalidOperationException("schedule.slot_owner_required");

        // A Studio owner must be the venue (DEC-094) — this also binds OwnSpace to the tenant it names; a
        // Practitioner owner (Self, personally) is unconstrained, so «особисто» in a rented hall is coherent.
        if (!resolvedOwner.IsCoherentWith(tenantId))
            throw new InvalidOperationException("schedule.slot_owner_tenant_mismatch");

        return (resolvedOwner, resolvedOrganizer);
    }

    // The owner rule when no organiser was named (every door before #7421): a tenant defaults to its own
    // studio, a venue-less slot must name a practitioner. The IsUnowned / coherence checks are the caller's.
    private static SlotOwner ResolveOwnerUnorganised(TenantId? tenantId, SlotOwner? ownedBy)
    {
        if (tenantId.HasValue)
            return ownedBy ?? SlotOwner.Studio(tenantId.Value);

        if (ownedBy is null)
            throw new InvalidOperationException("schedule.slot_owner_required");

        var resolvedOwner = ownedBy.Value;

        if (resolvedOwner.Kind != SlotOwnerKind.Practitioner)
            throw new InvalidOperationException("schedule.venueless_slot_requires_practitioner_owner");

        return resolvedOwner;
    }

    // The organiser a pre-#7421 owner implies: a studio owner organises its own space, a practitioner owns it
    // personally. The one place in code that mirrors the migration backfill's CASE.
    private static SlotOrganizer DeriveOrganizer(SlotOwner owner) => owner.Kind switch
    {
        SlotOwnerKind.Studio => SlotOrganizer.OwnSpace(new TenantId(owner.Id)),
        SlotOwnerKind.Practitioner => SlotOrganizer.Self(new PlatformActorId(owner.Id)),
        _ => throw new InvalidOperationException("schedule.slot_organiser_required"),
    };

    // #7860 — the place of an in-person draft that was saved without one. Create never lets a tenant's in-person class go
    // hall-less (the studio's own space is the default, #2534), so a draft opened without a hall is given that space
    // here, by the caller that resolved it, before anything is compared against the hall. Only an unopened,
    // in-person, tenant-owned draft that has none; anything else already has its place or must not have one.
    public void AssignSpace(HallId hallId)
    {
        if (!CreationPending || Status != ScheduleSlotStatus.Draft)
            throw new InvalidOperationException("schedule.slot_not_a_draft");

        if (!TenantId.HasValue)
            throw new InvalidOperationException("schedule.hall_requires_tenant");

        if (Format == ClassFormat.Online)
            throw new InvalidOperationException("schedule.online_class_has_no_venue");

        if (HallId.HasValue)
            return;

        HallId = hallId;
        Touch();
    }

    // DEC-362 B-5 / #7904 — a practitioner who rents a studio's hall owns the class (SlotOwner is the person) while the hall is the studio's by
    // lease: the draft is placed in the studio's hall and the venue becomes the studio, WITHOUT the owner changing — so it opens as the practitioner's
    // draft and the studio sees only the hall's occupancy (D18). The method does not know the lease; the caller that checked it (Application, from the
    // projection of Leasing's grants) is what makes this true. Only an unopened, in-person draft owned by a practitioner that has no place yet; the
    // same placement again is a no-op, a different one is refused.
    public void PlaceInLeasedHall(TenantId studio, HallId hall)
    {
        EnsureDraftMayTakeALeasedHall();

        if (TenantId.HasValue || HallId.HasValue)
        {
            if (TenantId == studio && HallId == hall)
                return;

            throw new InvalidOperationException("schedule.draft_already_placed");
        }

        TenantId = studio;
        HallId = hall;
        ForgetPlannedHall();
        Touch();
    }

    // #11695 — remembers the rented hall of a practitioner's own draft without placing it: the draft stays the person's alone until it is opened.
    public void PlanLeasedHall(PlannedLeasedHall place)
    {
        EnsureDraftMayTakeALeasedHall();

        if (TenantId.HasValue || HallId.HasValue)
            throw new InvalidOperationException("schedule.draft_already_placed");

        PlannedHallStudioId = place.Studio.Value;
        PlannedHallId = place.Hall;
        Touch();
    }

    private void EnsureDraftMayTakeALeasedHall()
    {
        if (!CreationPending || Status != ScheduleSlotStatus.Draft)
            throw new InvalidOperationException("schedule.slot_not_a_draft");

        if (Owner.Kind != SlotOwnerKind.Practitioner)
            throw new InvalidOperationException("schedule.draft_owner_not_practitioner");

        if (Format == ClassFormat.Online)
            throw new InvalidOperationException("schedule.online_class_has_no_venue");
    }

    private void ForgetPlannedHall()
    {
        PlannedHallStudioId = null;
        PlannedHallId = null;
    }

    // DEC-031: substitution — changes the instructor on an existing slot.
    public void AssignInstructor(StudioInstructorId instructorId)
    {
        EnsureNotCancelled();

        // A class with parts: the person leads every part that has no leader; parts already led are not touched (owner 2026-10-28). With every part led there is
        // nobody to substitute into, and saying so beats a "done" that changed nothing.
        if (Parts.Count > 0)
        {
            if (!FillLeaderlessParts(instructorId))
                throw new InvalidOperationException("schedule.parts_all_led");
        }
        else
        {
            InstructorId = instructorId;
        }

        Touch();
        AddDomainEvent(new SlotInstructorAssigned(TenantId, Id, instructorId, DateTimeOffset.UtcNow));
    }

    // DEC-255 D21-K9 (#7427) — replaces the leader of a class that has not begun. AssignInstructor stays the way to put someone into a leaderless class; this is for a
    // class that HAS a leader, and it remembers who was first assigned. A class with parts changes the parts the replaced leader led; parts led by anyone else keep
    // their leader. A series is the caller's loop over its future occurrences, one call (and one SlotLeaderReplaced) each. After the occurrence is open the Teacher
    // part is moved in Attendance instead (D21-K9), so a class that has begun is refused here.
    public void ReplaceLeader(StudioInstructorId newLeader, DateTimeOffset nowUtc)
    {
        EnsureNotCancelled();

        if (Status is not (ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm))
            throw new InvalidOperationException("schedule.slot_not_replaceable");

        if (TimeRange is not { } range || range.StartUtc <= nowUtc)
            throw new InvalidOperationException("schedule.class_already_started");

        var previous = InstructorId ?? throw new InvalidOperationException("schedule.no_leader_to_replace");

        if (newLeader == previous)
            throw new InvalidOperationException("schedule.leader_unchanged");

        if (Parts.Count > 0)
        {
            Parts = [.. Parts.Select(p => p.LeaderId == previous ? p with { LeaderId = newLeader } : p)];
            InstructorId = Parts[0].LeaderId;
        }
        else
        {
            InstructorId = newLeader;
        }

        OriginalLeaderId ??= previous;
        LeaderReplacedAtUtc = nowUtc;
        LeaderCannotComeAtUtc = null;

        Touch();
        AddDomainEvent(new SlotLeaderReplaced(TenantId, Id, OriginalLeaderId.Value, previous, newLeader, nowUtc));
        AddDomainEvent(new SlotInstructorAssigned(TenantId, Id, newLeader, nowUtc));
    }

    // DEC-255 D21-S1 (#10431) — the leader of a class that has not begun says she cannot come. She stays the leader until the host replaces her (EventTeacherFind: «Ви лишаєтесь
    // ведучою, доки заміну не призначено»); this only tells the space. The same window ReplaceLeader accepts, so the entry is offered exactly where the host can act on it. A second
    // report while one stands changes nothing and raises nothing. A class with parts counts every part's leader as «a leader of the class».
    public void ReportLeaderCannotCome(StudioInstructorId reporter, DateTimeOffset nowUtc)
    {
        EnsureNotCancelled();

        if (Status is not (ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm))
            throw new InvalidOperationException("schedule.slot_not_replaceable");

        if (TimeRange is not { } range || range.StartUtc <= nowUtc)
            throw new InvalidOperationException("schedule.class_already_started");

        var leads = InstructorId == reporter || Parts.Any(p => p.LeaderId == reporter);
        if (!leads)
            throw new InvalidOperationException("schedule.not_the_leader");

        if (LeaderCannotComeAtUtc.HasValue)
            return;

        LeaderCannotComeAtUtc = nowUtc;

        Touch();
        AddDomainEvent(new SlotLeaderCannotCome(TenantId, Id, reporter, nowUtc));
    }

    // #2805 — a slot is bookable only while it is open AND has not yet begun. ScheduleSlotStatus has no
    // terminal state, so a past class stays BookingOpen forever; without the time half, the public booking
    // path accepted a booking for a class that had already started.
    //
    // #3067 — this comment used to end "This is the one place the rule lives — every booking entry point
    // asks it rather than re-checking Status alone." That was not true, and the correction is the lesson:
    // **it is a predicate, and a predicate is asked, not obeyed.** Seven booking entry points existed and
    // three asked it; the in-app EventDetail path asked nothing, so a booking on a class that had already
    // happened was created and confirmed. The rule now ALSO lives where it cannot be skipped —
    // `Booking.Create` and `WaitlistEntry.Join` refuse it as an invariant (`booking.class_already_started`).
    //
    // This predicate is still useful and still correct: it lets a caller decide what to OFFER, cheaply,
    // before reaching the domain. It is simply not what makes the rule hold.
    public bool IsBookableAt(DateTimeOffset now) =>
        Status == ScheduleSlotStatus.BookingOpen && TimeRange is { } range && range.StartUtc > now;

    // #1904: self-service claim by a practitioner — narrower than AssignInstructor (admin substitution):
    // only from BookingOpen, only when unassigned. Distinct event keeps "studio moved someone in" vs
    // "practitioner claimed it themselves" separately auditable.
    public void ClaimByPractitioner(StudioInstructorId instructorId)
    {
        EnsureNotCancelled();

        if (Status != ScheduleSlotStatus.BookingOpen)
            throw new InvalidOperationException("schedule.slot_not_open_for_claim");

        // Claimed means no part is left without a leader; a class with parts is claimed into the parts that have none.
        if (Parts.Count > 0 ? !FillLeaderlessParts(instructorId) : InstructorId.HasValue)
            throw new InvalidOperationException("schedule.slot_already_claimed");

        if (Parts.Count == 0)
            InstructorId = instructorId;

        Touch();
        AddDomainEvent(new SlotClaimedByPractitioner(TenantId, Id, instructorId, DateTimeOffset.UtcNow));
    }

    // #3067 — a class that has already begun is a RECORD OF WHAT HAPPENED, and its time is the anchor other
    // aggregates point at: the attendance occurrence, its bookings, and the 24h reflection window hung off
    // that occurrence. Moving it after the fact does not merely look odd — it silently relocates something
    // other modules have already referenced.
    //
    // The rule is therefore not "editing a past class is nonsense" but the sharper one: fields other
    // aggregates depend on FREEZE once the class has begun; fields nobody else reads (its title, its
    // description) stay editable, because fixing a typo repairs the record's description while moving the
    // time falsifies when it happened. A new field joins the frozen set by that same test, not by a new
    // decision. (Rule and its rationale: Tesseract, 2026-07-20, answering the scope question on #3067.)
    //
    // `nowUtc` is passed rather than read: the aggregate knows its own start, so this is the one guard in
    // this change that needs no caller-supplied fact beyond the clock.
    //
    // TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4438) — `location` mirrors Create's convention (#4409): the
    // caller already has the Hall loaded for the hall-capacity invariant, so it costs no extra query.
    // Only an ACTUAL move raises ScheduleUpdated — an unchanged resubmission (the trap this method already
    // guards against, see the comment below) must not push a needless update to Google either.
    // D52-E6 (#7669): the parts and the length change in ONE edit. A given list replaces the stored one; its first part is the class's discipline and leader.
    public void UpdateTimeRange(TimeRange timeRange, DateTimeOffset nowUtc, string? location = null, IReadOnlyList<SlotPart>? parts = null)
    {
        if (!timeRange.IsValid())
        {
            throw new InvalidOperationException("schedule.slot_invalid_time_range");
        }

        EnsureNotCancelled();

        // A move keeps the length; a change of length breaks the sum of the parts. One part simply takes the new length; how to divide a new length among
        // several is not decided, so that edit is refused (schedule.parts_edit_unsupported) rather than guessed.
        var lengthChanged = TimeRange is { } kept && timeRange.EndUtc - timeRange.StartUtc != kept.EndUtc - kept.StartUtc;
        var replacement = ReplacementParts(parts, timeRange);
        if (replacement is null && lengthChanged && Parts.Count > 1)
            throw new InvalidOperationException("schedule.parts_edit_unsupported");

        // Refuse an actual MOVE, never an unchanged resubmission. The edit form posts every field, the
        // unmodified time included — so guarding on "is this slot past" alone would fail a title fix with
        // `schedule.slot_already_started`, and that would arrive as a separate bug report about being unable
        // to correct a typo. An equal range is a no-op and must stay silent.
        if (TimeRange is { } current && timeRange != current && nowUtc >= current.StartUtc)
        {
            throw new InvalidOperationException("schedule.slot_already_started");
        }

        CaptureTermsBaseline();

        var moved = timeRange != TimeRange;
        if (moved && Status is ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm && OriginalStart is null && TimeRange is { } told)
            OriginalStart = told.StartUtc;
        TimeRange = timeRange;
        var newLeader = (StudioInstructorId?)null;
        if (replacement is not null)
        {
            if (replacement[0].LeaderId != InstructorId)
                newLeader = replacement[0].LeaderId;

            Parts = replacement;
            Discipline = replacement[0].Discipline;
            InstructorId = replacement[0].LeaderId;
        }
        else if (lengthChanged && Parts.Count == 1)
        {
            Parts = [Parts[0] with { Minutes = (int)Math.Round((timeRange.EndUtc - timeRange.StartUtc).TotalMinutes) }];
        }

        Touch(nowUtc);

        if (newLeader is { } assigned)
            AddDomainEvent(new SlotInstructorAssigned(TenantId, Id, assigned, nowUtc));

        if ((moved || replacement is not null) && !CreationPending)
        {
            AddDomainEvent(new ScheduleUpdated(
                TenantId, Id, nowUtc, Title, timeRange.StartUtc, timeRange.EndUtc, ResolveLocation(location), Owner, Format,
                OriginalStart, EffectiveParts));
        }
    }

    // The list to store, or null when there is nothing to replace: none given, or the same parts sent back by a form that always posts them.
    private IReadOnlyList<SlotPart>? ReplacementParts(IReadOnlyList<SlotPart>? parts, TimeRange timeRange)
    {
        if (parts is null)
            return null;

        var resolved = ResolveParts(
            parts, parts.Count > 0 ? parts[0].Discipline?.Trim() ?? string.Empty : string.Empty, parts.Count > 0 ? parts[0].LeaderId : null, timeRange);

        // A class that has a leader is not left without one by an edit of its parts.
        if (InstructorId.HasValue && resolved[0].LeaderId is null)
            throw new InvalidOperationException("schedule.parts_disagree_with_slot");

        return resolved.SequenceEqual(EffectiveParts) ? null : resolved;
    }

    // #8129 — what the booked agreed to, as it stood BEFORE the first mutation of this unit of work: time, hall and price. Not persisted (EF maps only properties, a
    // private field is ignored, like DomainEvents) and never read outside ConcludeEdit. Captured once — by whichever of UpdateTimeRange / UpdateDetails runs first —
    // so an edit that calls both is compared against the state it started from, not against the half-edited one.
    private readonly record struct TermsBaseline(TimeRange? Range, HallId? HallId, long? PriceKopecks, string? Location);

    private TermsBaseline? _termsBaseline;

    private void CaptureTermsBaseline() => _termsBaseline ??= new TermsBaseline(TimeRange, HallId, PriceKopecks, Location);

    // #8129 — the end of an edit: raises exactly ONE ClassTermsChanged naming which terms moved, so the people booked into the class can be told once per edit however
    // many aggregate calls it took. The caller invokes it after UpdateTimeRange / UpdateDetails, before saving. Silent (and the baseline is dropped) when: nothing a
    // booked person agreed to changed (a title, capacity, description or discipline edit); the slot is a draft, creation-pending or cancelled (nobody is booked into
    // it); or the class had already begun (the same ground StudioAnnouncementHandlers suppresses on — what was agreed has been delivered). MoveOnline does not capture
    // a baseline, so it raises nothing here: ClassMovedOnline owns that notice.
    public void ConcludeEdit(DateTimeOffset nowUtc)
    {
        if (!CreationPending)
            EnsureDiscountMatchesPrice(PriceKopecks, PaymentTerms);

        if (_termsBaseline is not { } before)
            return;

        _termsBaseline = null;

        if (CreationPending || Status is ScheduleSlotStatus.Draft or ScheduleSlotStatus.Cancelled)
            return;

        if (before.Range is not { } previous || TimeRange is not { } current || nowUtc >= previous.StartUtc)
            return;

        var changed = ClassTermsChange.None;
        if (current != previous)
            changed |= ClassTermsChange.Time;
        // #12684 — a class with no hall is held at its address, so a new address is a change of place as a new hall is.
        if (HallId != before.HallId || (HallId is null && Location != before.Location))
            changed |= ClassTermsChange.Place;
        if (PriceKopecks != before.PriceKopecks)
            changed |= ClassTermsChange.Price;

        if (changed == ClassTermsChange.None)
            return;

        AddDomainEvent(new ClassTermsChanged(
            TenantId, Id, Guid.NewGuid(), nowUtc, changed, previous.StartUtc, previous.EndUtc, current.StartUtc, current.EndUtc,
            before.HallId, HallId, before.PriceKopecks, PriceKopecks, before.Location, Location));
    }

    // Edit an existing slot's descriptive fields (#2173). Re-runs the same invariants Create enforces —
    // the hall-capacity invariant (INV-SCH-HALL-001) whenever a hall is set, and the non-negative price
    // rule — so editing can never move a slot into a state the create path would have rejected. The
    // caller passes the current hall's capacity (loaded like the create handler); null hallCapacity
    // skips the hall check (no hall, or capacity unknown). Time is edited separately via UpdateTimeRange.
    // TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4438) — `location` mirrors Create's/UpdateTimeRange's
    // convention: the caller already has the target Hall loaded (for the hall-capacity invariant above),
    // so passing its name costs nothing extra.
    public void UpdateDetails(
        string title,
        string discipline,
        HallId? hallId,
        int capacity,
        long? priceKopecks,
        int? hallCapacity,
        string? description = null,
        string? location = null)
    {
        EnsureNotCancelled();

        // DEC-109 — a venue-less slot reaching here must not silently gain a hall with no tenant to own
        // it. #6523 narrows this to match CreateCore's own guard (`hallId.HasValue && !tenantId.HasValue`)
        // rather than refusing every edit of a tenant-less slot outright: the earlier, blanket
        // `!TenantId.HasValue` refusal predated any venue-less caller of this method and blocked editing
        // a venue-less slot's own title/capacity/price/description too, not only a hall assignment.
        if (hallId.HasValue && !TenantId.HasValue)
            throw new InvalidOperationException("schedule.hall_requires_tenant");

        // INV-SCH-013 — editing must not be a back door into a venue for an online class.
        if (Format == ClassFormat.Online && hallId.HasValue)
            throw new InvalidOperationException("schedule.online_class_has_no_venue");

        if (string.IsNullOrWhiteSpace(title))
            throw new InvalidOperationException("schedule.slot_title_required");

        // #2507 — editing must not be a back door out of the rule: clearing the discipline would make
        // an existing class vanish from every student's feed, silently.
        if (string.IsNullOrWhiteSpace(discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (title.Length > 120)
            throw new InvalidOperationException("schedule.slot_title_too_long");

        if (capacity <= 0)
            throw new InvalidOperationException("schedule.capacity_invalid");

        if (hallCapacity.HasValue && capacity > hallCapacity.Value)
            throw new InvalidOperationException("schedule.slot_capacity_exceeds_hall");

        // A smaller class must still be able to reach the minimum it was given: N is 1…capacity.
        if (MinBookingsCount > capacity)
            throw new InvalidOperationException("schedule.min_bookings_exceeds_capacity");

        if (RemindBelowCount > capacity)
            throw new InvalidOperationException("schedule.min_bookings_exceeds_capacity");

        EnsureIndividualHasOneSeat(EventType, capacity);

        if (priceKopecks < 0)
            throw new InvalidOperationException("schedule.price_negative");

        var normalizedTitle = title.Trim();
        var normalizedDiscipline = string.IsNullOrWhiteSpace(discipline) ? null : discipline.Trim();
        var normalizedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

        if (normalizedDescription is { Length: > 2000 })
            throw new InvalidOperationException("schedule.slot_description_too_long");

        // #4598 — mirrors UpdateTimeRange's own no-op guard: the edit form resubmits every field
        // unchanged, so saving without touching anything must not push a needless ScheduleUpdated to
        // consumers that cannot filter it (the Google Calendar re-PUT and the studio-group broadcast).
        var changed = normalizedTitle != Title
            || normalizedDiscipline != Discipline
            || hallId != HallId
            || capacity != Capacity
            || priceKopecks != PriceKopecks
            || normalizedDescription != Description;

        // The class's discipline is part 0's, so a change of it is a change of part 0 (a blank one was refused above, for every slot). Checked before anything is written:
        // renaming part 0 of «A, B, C-less» to a third discipline would make a class of three.
        IReadOnlyList<SlotPart>? renamedParts = null;
        if (Parts.Count > 0 && normalizedDiscipline != Parts[0].Discipline)
        {
            renamedParts = [Parts[0] with { Discipline = normalizedDiscipline! }, .. Parts.Skip(1)];
            EnsureDisciplineCap(renamedParts);
        }

        CaptureTermsBaseline();

        Title = normalizedTitle;
        Discipline = normalizedDiscipline;
        if (renamedParts is not null)
            Parts = renamedParts;
        HallId = hallId;
        Capacity = capacity;
        PriceKopecks = priceKopecks;
        Description = normalizedDescription;
        Touch();

        if (changed && !CreationPending && TimeRange is { } range)
        {
            AddDomainEvent(new ScheduleUpdated(
                TenantId, Id, DateTimeOffset.UtcNow, Title, range.StartUtc, range.EndUtc, ResolveLocation(location), Owner, Format, Parts: EffectiveParts));
        }
    }

    // #7306 — the edit of a DRAFT: the same fields as UpdateDetails, but only what is given is checked, because a
    // draft is allowed to be incomplete (it is completed, and every invariant enforced, by OpenBooking). Anything
    // that IS given is validated by the rule Create applies to it, so a draft can never hold a value Create would
    // have refused on its own. A slot that is no longer a draft goes through UpdateDetails, which keeps the whole
    // class valid at every save.
    public void UpdateDraftDetails(
        string title,
        string? discipline,
        HallId? hallId,
        int? capacity,
        long? priceKopecks,
        string? description = null)
    {
        if (Status != ScheduleSlotStatus.Draft)
            throw new InvalidOperationException("schedule.slot_not_a_draft");

        if (string.IsNullOrWhiteSpace(title))
            throw new InvalidOperationException("schedule.slot_title_required");

        if (title.Length > 120)
            throw new InvalidOperationException("schedule.slot_title_too_long");

        if (hallId.HasValue && !TenantId.HasValue)
            throw new InvalidOperationException("schedule.hall_requires_tenant");

        if (Format == ClassFormat.Online && hallId.HasValue)
            throw new InvalidOperationException("schedule.online_class_has_no_venue");

        if (capacity is <= 0)
            throw new InvalidOperationException("schedule.capacity_invalid");

        EnsureIndividualHasOneSeat(EventType, capacity);

        if (priceKopecks < 0)
            throw new InvalidOperationException("schedule.price_negative");

        var normalizedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (normalizedDescription is { Length: > 2000 })
            throw new InvalidOperationException("schedule.slot_description_too_long");

        Title = title.Trim();
        Discipline = string.IsNullOrWhiteSpace(discipline) ? null : discipline.Trim();
        HallId = hallId;
        Capacity = capacity;
        PriceKopecks = priceKopecks;
        Description = normalizedDescription;
        Touch();
    }

    // Mirrors CreateCore's own fallback (#4409) so ScheduleUpdated always carries a display-ready
    // location, matching ScheduleCreated's contract for the same downstream consumer.
    private static string ResolveLocation(string? location) =>
        string.IsNullOrWhiteSpace(location) ? "Online" : location.Trim();

    // INV-SCH-008/009/010 — the shape of an online class, enforced on the one path every slot passes
    // through. The room link IS the venue: no hall, no typed address, no GPS point. TenantId may stay set
    // (a studio's own online class), which DEC-109 already allows.
    private static MeetingLink? ResolveMeetingLink(
        ClassFormat format, string? meetingLink, HallId? hallId, string? location, GeoCoordinates? geoLocation)
    {
        if (!format.HasOnlinePart())
        {
            if (!string.IsNullOrWhiteSpace(meetingLink))
                throw new InvalidOperationException("schedule.meeting_link_requires_online");

            return null;
        }

        if (string.IsNullOrWhiteSpace(meetingLink))
            throw new InvalidOperationException("schedule.online_link_required");

        // #7308 / DEC-196 item 3 — a hybrid class is held somewhere AND online: it keeps its place (INV-SCH-008…010 restated).
        if (format == ClassFormat.Hybrid)
        {
            if (!hallId.HasValue && geoLocation is null && string.IsNullOrWhiteSpace(location))
                throw new InvalidOperationException("schedule.hybrid_class_requires_place");

            return FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(meetingLink);
        }

        if (hallId.HasValue || geoLocation is not null || !string.IsNullOrWhiteSpace(location))
            throw new InvalidOperationException("schedule.online_class_has_no_venue");

        return FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(meetingLink);
    }

    // INV-SCH-020 (#8950, owner 2026-10-28) — an in-person class with no studio names its place. Without one it is created without error and
    // every reader of a location string (ResolveLocation, ScheduleCreated, the iCal no-location convention) takes it for «Online». A studio's
    // class has the studio as its venue; an online class has no venue (INV-SCH-010); a hybrid class has its own rule (INV-SCH-008).
    private static void EnsureInPersonHasPlace(TenantId? tenantId, ClassFormat format, GeoCoordinates? geoLocation, string? location)
    {
        if (format == ClassFormat.InPerson && !tenantId.HasValue && geoLocation is null && string.IsNullOrWhiteSpace(location))
            throw new InvalidOperationException("schedule.place_required");
    }

    // INV-SCH-011 — the format is not editable. The Application layer hands over what the edit form posted
    // so a differing value is refused with a typed key instead of being silently ignored.
    public void EnsureFormatUnchanged(ClassFormat requested)
    {
        if (requested != Format)
            throw new InvalidOperationException("schedule.format_locked");
    }

    // INV-SCH-012 — the link stays repairable until the class ENDS, not until it starts (UpdateTimeRange's
    // freeze): a dead Zoom room mid-class must be fixable, and no other aggregate points at the link. Not
    // Pro-gated — a lapsed host can still repair a class that exists (DEC-163). `nowUtc` is passed, not read.
    public void SetMeetingLink(string? meetingLink, DateTimeOffset nowUtc)
    {
        EnsureNotCancelled();

        if (!Format.HasOnlinePart())
            throw new InvalidOperationException("schedule.meeting_link_requires_online");

        if (TimeRange is { } range && nowUtc >= range.EndUtc)
            throw new InvalidOperationException("schedule.slot_already_ended");

        var link = FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(meetingLink);

        if (MeetingLink == link)
            return;

        MeetingLink = link;
        Touch(nowUtc);
        AddDomainEvent(new SlotMeetingLinkChanged(TenantId, Id, nowUtc));
    }

    // DEC-236 item 3 / INV-SCH-011's one narrow exception — an in-person class becomes online, and only as a part of cancelling the hall rental
    // it sits in (the caller, an operation composed in Web, is what makes that true; the aggregate cannot know). Before the start, never on a
    // cancelled class. The hall, the typed address and the GPS point go (INV-SCH-010); the link follows INV-SCH-012. TenantId and Owner do NOT
    // change (D18-T4): the class stays the owner's, only its venue is gone. Bookings are not touched — the class is the same class.
    //
    // A repeat with the SAME link on a class already moved is a no-op, so a retry after a failure further along the operation is safe; any other
    // online class is refused, because this is not a general format change (the edit form keeps EnsureFormatUnchanged). `nowUtc` is passed, not read.
    public void MoveOnline(string? meetingLink, DateTimeOffset nowUtc)
    {
        EnsureNotCancelled();

        var link = FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(meetingLink);

        if (Format == ClassFormat.Online)
        {
            if (MeetingLink == link)
                return;

            throw new InvalidOperationException("schedule.class_already_online");
        }

        if (TimeRange is not { } range)
            throw new InvalidOperationException("schedule.slot_time_required");

        if (nowUtc >= range.StartUtc)
            throw new InvalidOperationException("schedule.slot_already_started");

        Format = ClassFormat.Online;
        MovedOnlineAtUtc = nowUtc;
        HallId = null;
        ForgetPlannedHall();
        GeoLocation = null;
        Location = ResolveLocation(null);
        MeetingLink = link;
        Touch(nowUtc);

        if (!CreationPending)
        {
            AddDomainEvent(new ScheduleUpdated(
                TenantId, Id, nowUtc, Title, range.StartUtc, range.EndUtc, Location, Owner, Format, Parts: EffectiveParts));
            // #7902 — the fact the people booked need told (ScheduleUpdated reaches no person), with no link.
            AddDomainEvent(new ClassMovedOnline(TenantId, Id, nowUtc));
        }
    }

    // INV-SCH-020 (#8950, layer 2) — the place of a class that already exists. Location and GeoLocation had no writer after construction except
    // MoveOnline, so a class created without an address (a draft, or one made before the rule) could never be given one. Only a class with no studio:
    // a studio's class has the studio as its venue (and a request to a foreign studio takes the studio's hall, not an address), an online class has no
    // venue at all (INV-SCH-010). A place must remain after the call — this cannot clear one. TenantId, Owner and the bookings do not change; the
    // calendar is told the location moved. The same place again is a no-op, so a retry is safe. `nowUtc` is passed, not read.
    public void SetPlace(string? location, GeoCoordinates? geoLocation, DateTimeOffset nowUtc)
    {
        EnsureNotCancelled();

        if (Format == ClassFormat.Online)
            throw new InvalidOperationException("schedule.online_class_has_no_venue");

        if (TenantId.HasValue || IsHostingRequestDraft)
            throw new InvalidOperationException("schedule.slot_has_a_venue");

        var address = string.IsNullOrWhiteSpace(location) ? null : location.Trim();
        if (address is null && geoLocation is null)
            throw new InvalidOperationException("schedule.place_required");

        // #11695 — an address given is the place chosen instead of the rented hall.
        ForgetPlannedHall();

        if (address == Location && geoLocation == GeoLocation)
            return;

        Location = address;
        GeoLocation = geoLocation;
        Touch(nowUtc);

        if (!CreationPending && TimeRange is { } range)
        {
            AddDomainEvent(new ScheduleUpdated(
                TenantId, Id, nowUtc, Title, range.StartUtc, range.EndUtc, ResolveLocation(Location), Owner, Format, Parts: EffectiveParts));
            AddDomainEvent(new ClassPlaceSet(TenantId, Id, nowUtc));
        }
    }

    // #12684 — the edit's address: an in-person class with no hall, a studio's or a teacher's own. A class in a hall (and a request to a foreign studio, which takes
    // that studio's hall) refuses it. The old map point goes with the old address. The same address again is a no-op; the people booked are told by ConcludeEdit.
    public void ChangeAddress(string? address, DateTimeOffset nowUtc)
    {
        EnsureNotCancelled();

        if (Format == ClassFormat.Online)
            throw new InvalidOperationException("schedule.online_class_has_no_venue");

        if (HallId is not null || IsHostingRequestDraft)
            throw new InvalidOperationException("schedule.slot_has_a_venue");

        if (string.IsNullOrWhiteSpace(address))
            throw new InvalidOperationException("schedule.place_required");

        var next = address.Trim();
        if (next == Location)
            return;

        var hadNoPlace = Location is null && GeoLocation is null;
        CaptureTermsBaseline();
        ForgetPlannedHall();
        Location = next;
        GeoLocation = null;
        Touch(nowUtc);

        if (!CreationPending && TimeRange is { } range)
        {
            AddDomainEvent(new ScheduleUpdated(
                TenantId, Id, nowUtc, Title, range.StartUtc, range.EndUtc, ResolveLocation(Location), Owner, Format, Parts: EffectiveParts));
            if (hadNoPlace)
                AddDomainEvent(new ClassPlaceSet(TenantId, Id, nowUtc));
        }
    }

    // #6978 — the join window as a pure rule. Says only whether the link MAY be shown now; whether this
    // viewer is a confirmed participant is Booking's fact and is composed in the Web layer (Scheduling
    // cannot reference Booking). The host and instructor read the link through the edit read instead,
    // which has no window.
    public bool TryRevealMeetingLink(DateTimeOffset nowUtc, out MeetingLink link)
    {
        if (Format.HasOnlinePart()
            && MeetingLink is { } current
            && Status != ScheduleSlotStatus.Cancelled
            && TimeRange is { } window
            && nowUtc >= window.StartUtc - MeetingLinkUnlockLead
            && nowUtc < window.EndUtc + MeetingLinkGrace)
        {
            link = current;
            return true;
        }

        link = default;
        return false;
    }

    // #3330 — edit-mode retype: Class ↔ Masterclass is a relabelling (both are single-occurrence slots),
    // but Series is not a choice this method can grant or revoke — it requires N sibling slots sharing a
    // RecurrenceGroupId, which only CreateSlotSeriesHandler ever mints. The guard below refuses both
    // directions: claiming Series without one, and abandoning Series while one is still assigned.
    public void SetEventType(ScheduleEventType eventType)
    {
        EnsureNotCancelled();
        EnsureEventTypeAgreesWithRecurrence(eventType, RecurrenceGroupId);
        EnsureIndividualHasOneSeat(eventType, Capacity);

        // INV-SCH-007 — the flag is fixed at creation, so the type it depends on is fixed with it.
        if (ByInvitation && eventType != ScheduleEventType.Individual)
            throw new InvalidOperationException("schedule.by_invitation_requires_individual");

        EventType = eventType;
        Touch();
    }

    // INV-SCH-006
    private static void EnsureIndividualHasOneSeat(ScheduleEventType eventType, int? capacity)
    {
        if (eventType == ScheduleEventType.Individual && capacity.HasValue && capacity != 1)
            throw new InvalidOperationException("schedule.individual_capacity_must_be_one");
    }

    private static void EnsureEventTypeAgreesWithRecurrence(ScheduleEventType eventType, Guid? recurrenceGroupId)
    {
        if (eventType == ScheduleEventType.Series && recurrenceGroupId is null)
            throw new InvalidOperationException("schedule.event_type_series_requires_recurrence");

        if (eventType != ScheduleEventType.Series && recurrenceGroupId is not null)
            throw new InvalidOperationException("schedule.event_type_series_locked");
    }

    // #2095 — sets the class cover image (a media URL from FlowOS.Media.MediaUploadService), independent
    // of UpdateDetails: the create/edit form uploads the file first, then carries only the resulting URL
    // here — the same upload-then-store-URL shape as Hall.PhotoUrl. Null/whitespace clears the image
    // (empty state), matching how a blank Опис clears the description.
    // #13151 — the edit of an existing class. The text is printed on the back of the Wallet pass, so the pass must learn of it; nobody is notified (DEC-274 item 5),
    // which is why this is its own event and not ScheduleUpdated.
    public void ChangeWhatToBring(string? text, DateTimeOffset nowUtc)
    {
        var before = WhatToBring;
        SetWhatToBring(text);
        if (WhatToBring == before)
            return;

        Touch(nowUtc);
        if (!CreationPending)
            AddDomainEvent(new SlotWhatToBringChanged(TenantId, Id, nowUtc));
    }

    // #7476 — set, replace or clear (blank = clear). Raises no event: a class being created has no pass yet, and an edit goes through ChangeWhatToBring.
    public void SetWhatToBring(string? text)
    {
        var normalized = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        if (normalized is { Length: > WhatToBringMaxLength })
            throw new InvalidOperationException("schedule.what_to_bring_too_long");

        WhatToBring = normalized;
    }

    public void SetCoverImage(string? coverImageUrl)
    {
        EnsureNotCancelled();
        CoverImageUrl = string.IsNullOrWhiteSpace(coverImageUrl) ? null : coverImageUrl.Trim();
        Touch();
    }

    // TRC-ICAL-FEED-001 (#4403) — the sole way to change the flag; a boolean has no invariant to enforce
    // and no reason to raise a domain event (the feed generator polls the query, it does not subscribe).
    public void SetIncludeInPublicFeed(bool includeInPublicFeed)
    {
        IncludeInPublicFeed = includeInPublicFeed;
        Touch();
    }

    // DEC-250 D21-P3/K4 (#7423) — edit the payment terms. They are set freely at creation (no bookings can
    // exist yet) and LOCKED once the class has its first booking: changing what a class costs after people
    // have paid-or-committed rewrites the deal they signed up for. `hasBookings` is a fact Scheduling cannot
    // know (it holds no booking state) — the Web composition hands it over, exactly as EnsureFormatUnchanged
    // is given the posted format. The no-op guard comes BEFORE the lock (like UpdateDetails/UpdateTimeRange):
    // the edit form resubmits every field, so an unchanged resubmit must stay silent and must not trip the
    // lock. The whole VO locks atomically — timing and trial freeze together. Raises no event; a reader of
    // terms (Payments/Booking) polls the slot, it does not subscribe.
    public void SetPaymentTerms(PaymentTerms terms, bool hasBookings)
    {
        EnsureNotCancelled();
        terms.EnsureValid();

        if (terms == PaymentTerms)
            return;

        if (hasBookings)
            throw new InvalidOperationException("schedule.payment_terms_locked");

        PaymentTerms = terms;
        Touch();
    }

    // Replaces the whole set. The sensitive audiences are refused until the privacy review of DEC-354 is recorded for a class (#7671); an unknown key is refused too. Raises no event; readers poll the slot.
    public void SetAudiences(IReadOnlyCollection<string> audienceKeys, bool allowSensitive = false)
    {
        var keys = audienceKeys.Select(k => k?.Trim() ?? string.Empty).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var key in keys)
        {
            if (!allowSensitive && AudienceCatalogue.Sensitive.Contains(key, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("schedule.audience_not_yet_available");

            if (!AudienceCatalogue.All.Contains(key, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("schedule.audience_unknown");
        }

        var ordered = AudienceCatalogue.All.Where(n => keys.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
        if (ordered.SequenceEqual(Audiences))
            return;

        EnsureNotCancelled();
        Audiences = ordered;
        Touch();
    }

    // D52-X10b — no leader's word, no booking state: the host says what the class is. A repeat of the current value is a silent no-op. Raises no event; readers poll the slot. Not refused on a cancelled class: the backfill
    // stamps every class that is still read, and a cancelled one is never booked.
    public void SetConfidentialByDefault(bool byDefault)
    {
        if (byDefault == ConfidentialByDefault)
            return;

        ConfidentialByDefault = byDefault;
        Touch();
    }

    // DEC-354 / D52-X10 (#7673, R2, R5) — the leader's switch. ON is refused for a class whose data its leader does not own (the payee of a space-owned class sees the payer, so the row cannot
    // be hidden); OFF is refused once anyone has booked, because they booked under the promise. Both facts are the caller's: Scheduling holds no booking state and does not know who leads «особисто»
    // (the same hand-over as SetPaymentTerms). A repeat of the current value is a silent no-op, before either check. Raises no event; readers poll the slot.
    public void SetConfidential(bool confidential, bool leaderOwnsTheData, bool hasBookings)
    {
        EnsureNotCancelled();

        if (confidential == Confidential)
            return;

        if (confidential && !leaderOwnsTheData)
            throw new InvalidOperationException("schedule.confidential_requires_leader_owned");

        if (!confidential && hasBookings)
            throw new InvalidOperationException("schedule.confidential_locked");

        Confidential = confidential;
        Touch();
    }

    // D52-B1 / #10300 — sets or clears (null) the rule. Unlike the payment terms it is NOT locked by bookings: it changes nothing the booked agreed to pay
    // for, only when the class may be called off, and the owner can still cancel by hand at any moment. A class that has begun is past it.
    // `nowUtc` is given by a caller editing a LIVE class: a rule whose moment has already passed is not checked afterwards (the same rule as a class made after its
    // moment). A caller setting it on a slot not yet open passes none; OpenBooking judges it then.
    public void SetMinBookingsRule(MinBookingsRule? rule, DateTimeOffset? nowUtc = null)
    {
        EnsureNotCancelled();
        rule?.EnsureValid(Capacity);

        if (rule?.MinBookings == MinBookingsCount && rule?.HoursBefore == MinBookingsHoursBefore)
            return;

        MinBookingsCount = rule?.MinBookings;
        MinBookingsHoursBefore = rule?.HoursBefore;
        MinBookingsCheckedAtUtc = null;
        if (Status == ScheduleSlotStatus.BookingOpen && nowUtc is { } now)
            MarkMinBookingsCheckedIfMomentPassed(now);

        Touch();
    }

    // #13155 (D52-X104) — the class's rule for «few are booked»: at most one of the cancel rule and the reminder. Both null = nothing (the default). A caller that holds both is wrong, not
    // clever: the owner ruled they are never on together, so it is refused rather than one quietly winning.
    public void ApplyLowAttendanceRule(MinBookingsRule? cancel, int? remindBelow, DateTimeOffset? nowUtc = null)
    {
        if (cancel is not null && remindBelow is not null)
            throw new InvalidOperationException("schedule.min_bookings_invalid");

        EnsureNotCancelled();
        if (remindBelow is { } minimum)
        {
            if (minimum < 1)
                throw new InvalidOperationException("schedule.min_bookings_invalid");
            if (Capacity is { } seats && minimum > seats)
                throw new InvalidOperationException("schedule.min_bookings_exceeds_capacity");
        }

        SetMinBookingsRule(cancel, nowUtc);
        if (RemindBelowCount == remindBelow)
            return;

        RemindBelowCount = remindBelow;
        Touch();
    }

    private void MarkMinBookingsCheckedIfMomentPassed(DateTimeOffset nowUtc)
    {
        if (MinBookings is { } rule && TimeRange is { } range && rule.CheckAtUtc(range.StartUtc) <= nowUtc)
            MinBookingsCheckedAtUtc = nowUtc;
    }

    // Due: an open class with the rule, not yet checked, whose moment has come and which has not begun. A paused, moved or alarmed class is not due — it is not
    // open for booking, and the check waits until it is again.
    public bool IsMinBookingsCheckDue(DateTimeOffset nowUtc) =>
        Status == ScheduleSlotStatus.BookingOpen
        && MinBookingsCheckedAtUtc is null
        && MinBookings is { } rule
        && TimeRange is { } range
        && nowUtc < range.StartUtc
        && nowUtc >= rule.CheckAtUtc(range.StartUtc);

    // The one check. `booked` is the number of active bookings (the waitlist is not counted). Fewer than the minimum: the class is cancelled by the ordinary
    // cancellation, with the numbers on the event. Otherwise it goes on as usual and is not looked at again, even if someone cancels afterwards. True = cancelled.
    public bool CompleteMinBookingsCheck(int booked, DateTimeOffset nowUtc)
    {
        if (!IsMinBookingsCheckDue(nowUtc))
            throw new InvalidOperationException("schedule.min_bookings_check_not_due");

        var rule = MinBookings!.Value;
        MinBookingsCheckedAtUtc = nowUtc;
        if (booked >= rule.MinBookings)
        {
            Touch(nowUtc);
            return false;
        }

        CancelCore(MinBookingsCancelReason, nowUtc, booked, rule.MinBookings);
        return true;
    }

    // The reason code a class cancelled by the rule carries on ClassCancelled.
    public const string MinBookingsCancelReason = "min_bookings";

    // `silent`: the state transition without the individual announcement — for a caller that opens many
    // occurrences in one operation and will raise ONE batch-level fact for the group instead (#4599,
    // CreateSlotSeriesHandler + RaiseSeriesOpened below). Status still flips and Sequence still advances
    // identically either way; only the event is withheld, because the caller already knows it will speak
    // for this occurrence.
    //
    // #7306 — this is also where a draft becomes a class, so it is where every invariant Create enforces is
    // enforced for a slot that was allowed to be incomplete: a time range that is valid and (for a slot born as
    // a draft) not already in the past, a positive capacity within the hall's, a discipline, a non-negative price.
    // The SAME message keys as Create, so a client that reads them needs nothing new. `hallCapacity` is the
    // caller's (it has the hall loaded, like Create's caller); null skips the hall check, as it does there. A slot
    // that was created whole already satisfies all of it, so for those this changes nothing — except that an
    // incomplete one can no longer be opened.
    //
    // A slot born as a draft raises ScheduleCreated (and SlotInstructorAssigned) HERE, once, with its real
    // start/end/capacity, instead of at CreateDraft — see CreationPending. `location` is the display string
    // Create takes for the same event.
    public void OpenBooking(bool silent = false, int? hallCapacity = null, string? location = null, DateTimeOffset? nowUtc = null)
    {
        EnsureNotCancelled();

        // #12066 — opening is the way out of a draft only. An open class is already open: no second BookingOpened. A paused, alarmed or moved class
        // leaves its state through its own transition (Resume, EndAlarm, ChooseNewTime) and that transition's event; opening it here would skip both.
        if (Status is ScheduleSlotStatus.BookingOpen)
            return;
        if (Status is not ScheduleSlotStatus.Draft)
            throw new InvalidOperationException("schedule.slot_not_openable");

        if (IsHostingRequestDraft)
            throw new InvalidOperationException("schedule.hosting_request_required");

        var openedAt = nowUtc ?? DateTimeOffset.UtcNow;
        EnsureCompleteToOpen(hallCapacity, openedAt);

        var wasPending = CreationPending;
        CreationPending = false;
        Status = ScheduleSlotStatus.BookingOpen;
        BookingOpenedAtUtc ??= openedAt;
        MarkMinBookingsCheckedIfMomentPassed(openedAt);
        Touch();

        if (wasPending)
        {
            var range = TimeRange!.Value;
            AddDomainEvent(new ScheduleCreated(
                TenantId, Id, DateTimeOffset.UtcNow, Capacity!.Value, Title, range.StartUtc, range.EndUtc,
                ResolveLocation(location ?? Location), HallId?.Value, Owner, Format, Parts: EffectiveParts));

            if (InstructorId.HasValue)
                AddDomainEvent(new SlotInstructorAssigned(TenantId, Id, InstructorId.Value, DateTimeOffset.UtcNow));
        }

        if (!silent)
            AddDomainEvent(new BookingOpened(TenantId, Id, DateTimeOffset.UtcNow, Capacity!.Value));
    }

    // #9039 — fewer seats than people already booked would read "3 of 2". Scheduling holds no booking state (DEC-250 K4), so the count is a fact the edit handler brings in through
    // ISlotBookedCountReader. Only a CHANGE is judged: a class already over its seats (saved before this rule) must still take a new title.
    public void EnsureCapacityCoversBooked(int newCapacity, int bookedCount)
    {
        if (newCapacity != Capacity && newCapacity < bookedCount)
            throw new InvalidOperationException("scheduling.capacity_below_booked");
    }

    // D21-P2 (owner 2026-10-21): the first-lesson offer is a discount on a PRICE. It is a rule about the PAIR, so an edit that changes both is checked once, after both (ConcludeEdit),
    // and the edit handler asks it beforehand with the values it is about to apply, so a refusal leaves the tracked class untouched. A class with none (no price, or 0) has nothing to take it from, so an offer on it — Free or a percent — is
    // refused rather than stored and silently meaning nothing at booking.
    public static void EnsureDiscountMatchesPrice(long? priceKopecks, PaymentTerms terms)
    {
        if (terms.TrialKind != TrialOfferKind.None && priceKopecks is null or 0)
            throw new InvalidOperationException("scheduling.discount_on_free_class");
    }

    private void EnsureCompleteToOpen(int? hallCapacity, DateTimeOffset nowUtc)
    {
        if (CreationPending)
            EnsureDiscountMatchesPrice(PriceKopecks, PaymentTerms);

        if (string.IsNullOrWhiteSpace(Title))
            throw new InvalidOperationException("schedule.slot_title_required");

        if (string.IsNullOrWhiteSpace(Discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        // INV-SCH-008: an online class has its link. A draft may be born without one; it cannot be opened without.
        if (Format.HasOnlinePart() && MeetingLink is null)
            throw new InvalidOperationException("schedule.online_link_required");

        // #7308 — a hybrid draft may be born without its place; it cannot be opened without one.
        if (Format == ClassFormat.Hybrid && HallId is null && GeoLocation is null && string.IsNullOrWhiteSpace(Location))
            throw new InvalidOperationException("schedule.hybrid_class_requires_place");

        // INV-SCH-020 — a draft is born without its place; a class with no studio cannot be opened without one. Only a draft is checked
        // here: a class created whole passed EnsureInPersonHasPlace when it was made.
        if (CreationPending)
            EnsureInPersonHasPlace(TenantId, Format, GeoLocation, Location);

        if (TimeRange is not { } range || !range.IsValid())
            throw new InvalidOperationException("schedule.slot_invalid_time_range");

        // A live create never mints a past-started class (#3351). A slot that was created whole passed that
        // check when it was made, and one seeded as a historical fixture is OPENED after its time on purpose, so
        // only a slot born as a draft — whose time may have been entered long before it is opened — is held to it.
        if (CreationPending && range.StartUtc <= nowUtc)
            throw new InvalidOperationException("schedule.slot_start_in_past");

        if (Capacity is not { } capacity || capacity <= 0)
            throw new InvalidOperationException("schedule.capacity_invalid");

        if (hallCapacity.HasValue && capacity > hallCapacity.Value)
            throw new InvalidOperationException("schedule.slot_capacity_exceeds_hall");

        EnsureIndividualHasOneSeat(EventType, capacity);

        if (PriceKopecks < 0)
            throw new InvalidOperationException("schedule.price_negative");
    }

    // #4599 — the batch-level companion to OpenBooking(silent: true): raised on the series' first
    // occurrence once, after every occurrence has opened silently, so a fan-out consumer hears "N classes
    // scheduled" instead of N near-identical "one class scheduled" messages. Refuses a lone occurrence
    // (nothing to collapse) and a slot outside a series (RecurrenceGroupId is what makes "the group" mean
    // anything).
    public void RaiseSeriesOpened(int occurrenceCount)
    {
        if (RecurrenceGroupId is not { } groupId)
            throw new InvalidOperationException("schedule.slot_not_in_series");

        if (occurrenceCount < 2)
            throw new InvalidOperationException("schedule.series_occurrence_count_invalid");

        AddDomainEvent(new SlotSeriesOpened(TenantId, groupId, Id, Title, TimeRange!.Value.StartUtc, occurrenceCount, DateTimeOffset.UtcNow));
    }

    // #9204 — a draft is removed, not cancelled: nobody was told about it, so there is no reason to give. The aggregate only says whether it may go
    // (a class that was opened for booking is not a draft and leaves through Cancel with its reason); the caller removes the row.
    public void EnsureDeletableDraft()
    {
        if (Status != ScheduleSlotStatus.Draft)
            throw new InvalidOperationException("schedule.slot_not_a_draft");
    }

    // A cancellation is exactly the kind of mutation other aggregates depend on — it refunds bookings,
    // promotes the waitlist, and rewrites what happened — so it FREEZES once the class has begun, by the same
    // rule UpdateTimeRange applies to the time field (#3067's freeze test, #3230). A class that already
    // started did happen: its record is closed by attendance/sealing, not undone by a cancel. `nowUtc` is
    // passed rather than read, matching UpdateTimeRange — the aggregate knows its own start.
    public void Cancel(string reasonCode, DateTimeOffset nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        // #12070 — a class is cancelled once: a second cancel (a double tap, a second tab, a retried request) changes nothing and raises nothing,
        // as EnterAlarm and every Booking.Cancel* already do. Checked before the start, so a repeat after the start is still a no-op, not a refusal.
        if (Status == ScheduleSlotStatus.Cancelled)
            return;

        // A moved class has no time to have started: the time it had is the one it was moved from (DEC-385), so the host may still cancel it.
        if (Status != ScheduleSlotStatus.MovedPending && TimeRange is { } range && nowUtc >= range.StartUtc)
        {
            throw new InvalidOperationException("schedule.slot_already_started");
        }

        CancelCore(reasonCode, nowUtc);
    }

    // #7347 / DEC-359 — the space's rule for an alarm is «Скасовуємо»: a class that has begun may be cancelled, but ONLY as the way out of an alarm. A
    // manual Cancel of a started class still refuses; this is not a second way for a person to do it, it is what the alarm rule does.
    public void CancelFromAlarm(string reasonCode, DateTimeOffset nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        // #12070 — already cancelled (by hand, or by an earlier delivery of the same alarm): nothing to do and nothing to raise.
        if (Status == ScheduleSlotStatus.Cancelled)
            return;

        if (Status != ScheduleSlotStatus.Alarm)
            throw new InvalidOperationException("schedule.slot_not_in_alarm");

        CancelCore(reasonCode, nowUtc);
    }

    private void CancelCore(string reasonCode, DateTimeOffset nowUtc, int? booked = null, int? minBookings = null)
    {

        // Read BEFORE the overwrite — see ClassCancelled.WasBookingOpen for why it is on the event.
        var wasBookingOpen = Status is ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm or ScheduleSlotStatus.MovedPending;
        var alarmSince = AlarmSinceUtc;
        Status = ScheduleSlotStatus.Cancelled;
        ResumeAtUtc = null;
        AlarmSinceUtc = null;
        Touch(nowUtc);

        // An alarm that ends because the class is cancelled still ends: whoever began counting the class as held on ClassAlarmEntered
        // must be told it stopped, or the hold outlives the class.
        if (alarmSince is { } since)
            AddDomainEvent(new ClassAlarmEnded(TenantId, Id, nowUtc, since));

        // A draft that was never opened was never announced (CreationPending), so there is nothing to retract:
        // raising ClassCancelled would tell the calendar, the rent canceller and the studio about a class none of
        // them ever heard of.
        if (!CreationPending)
            AddDomainEvent(new ClassCancelled(TenantId, Id, nowUtc, reasonCode, wasBookingOpen, booked, minBookings));
    }

    // #7309 / DEC-182 item 3, DEC-192 F2 — the host stops a class by hand and says when it goes on; no reason is asked.
    // Only an open class pauses (a draft is nobody's class, a cancelled one is over), one that has not ended, and the
    // promised time is ahead of now. A paused class is not bookable (IsBookableAt is BookingOpen-only) but stays listed
    // and keeps its hall, its bookings and its place in every availability check (those exclude only Cancelled).
    public void Pause(DateTimeOffset resumeAtUtc, DateTimeOffset nowUtc)
    {
        EnsureNotCancelled();

        if (Status == ScheduleSlotStatus.Paused)
            throw new InvalidOperationException("schedule.slot_already_paused");

        if (Status != ScheduleSlotStatus.BookingOpen)
            throw new InvalidOperationException("schedule.slot_not_open_for_pause");

        if (TimeRange is { } range && nowUtc >= range.EndUtc)
            throw new InvalidOperationException("schedule.slot_already_ended");

        if (resumeAtUtc <= nowUtc)
            throw new InvalidOperationException("schedule.resume_time_in_past");

        Status = ScheduleSlotStatus.Paused;
        ResumeAtUtc = resumeAtUtc;
        Touch(nowUtc);
        AddDomainEvent(new ClassPaused(TenantId, Id, nowUtc, resumeAtUtc));
    }

    public void Resume(DateTimeOffset nowUtc)
    {
        if (Status != ScheduleSlotStatus.Paused)
            throw new InvalidOperationException("schedule.slot_not_paused");

        Status = ScheduleSlotStatus.BookingOpen;
        ResumeAtUtc = null;
        Touch(nowUtc);
        AddDomainEvent(new ClassResumed(TenantId, Id, nowUtc));
    }

    // #7347 / DEC-229 item 5 — an alarm holds a class that is open for booking or paused, and not yet over. It changes neither the bookings,
    // the payment nor the hall, and the class stays listed; like Paused it is not bookable. An alarm overrides a pause (owner 2026-10-28): the
    // pause's resume time is kept, so EndAlarm gives the pause back. A second signal for the same alarm is not an error (a source may repeat
    // itself, an outbox may redeliver), so a class already in Alarm is left as it is.
    public void EnterAlarm(DateTimeOffset nowUtc)
    {
        EnsureNotCancelled();

        if (Status == ScheduleSlotStatus.Alarm)
            return;

        if (Status is not (ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused))
            throw new InvalidOperationException("schedule.slot_not_open_for_alarm");

        if (TimeRange is { } range && nowUtc >= range.EndUtc)
            throw new InvalidOperationException("schedule.slot_already_ended");

        // INV-SCH-020 / DEC-385 item 8 — an alarm is a fact about a place; a class with no studio and no place has none to be in an alarm.
        if (Format == ClassFormat.InPerson && !TenantId.HasValue && GeoLocation is null && string.IsNullOrWhiteSpace(Location))
            throw new InvalidOperationException("schedule.alarm_requires_place");

        Status = ScheduleSlotStatus.Alarm;
        AlarmSinceUtc = nowUtc;
        Touch(nowUtc);
        AddDomainEvent(new ClassAlarmEntered(TenantId, Id, nowUtc));
    }

    public void EndAlarm(DateTimeOffset nowUtc)
    {
        if (Status != ScheduleSlotStatus.Alarm || AlarmSinceUtc is not { } since)
            throw new InvalidOperationException("schedule.slot_not_in_alarm");

        Status = ResumeAtUtc is null ? ScheduleSlotStatus.BookingOpen : ScheduleSlotStatus.Paused;
        AlarmSinceUtc = null;
        Touch(nowUtc);
        AddDomainEvent(new ClassAlarmEnded(TenantId, Id, nowUtc, since));
    }

    // #7347 / DEC-385 item 6 — an alarm that outlasted the space's threshold moves the class: it leaves Alarm for MovedPending, keeping its bookings, its payment and
    // its hall, and waits for the host to choose the new time. The time it had is remembered as OriginalStart (D13-R5), so the booked are told what it was.
    public void MoveFromAlarm(DateTimeOffset nowUtc)
    {
        if (Status != ScheduleSlotStatus.Alarm || AlarmSinceUtc is not { } since)
            throw new InvalidOperationException("schedule.slot_not_in_alarm");

        var was = TimeRange?.StartUtc ?? nowUtc;
        OriginalStart ??= was;
        Status = ScheduleSlotStatus.MovedPending;
        ResumeAtUtc = null;
        AlarmSinceUtc = null;
        Touch(nowUtc);
        AddDomainEvent(new ClassAlarmEnded(TenantId, Id, nowUtc, since));
        AddDomainEvent(new ClassMovedPending(TenantId, Id, nowUtc, was));
    }

    // The host's choice of a new time for a moved class: the class is open for booking again, at the same length (a change of length would break the sum of its
    // parts, as in UpdateTimeRange), and ScheduleUpdated tells the calendar the way any other move does.
    public void ChooseNewTime(TimeRange timeRange, DateTimeOffset nowUtc, string? location = null)
    {
        if (Status != ScheduleSlotStatus.MovedPending)
            throw new InvalidOperationException("schedule.slot_not_moved_pending");

        if (!timeRange.IsValid())
            throw new InvalidOperationException("schedule.slot_invalid_time_range");

        if (timeRange.StartUtc <= nowUtc)
            throw new InvalidOperationException("schedule.new_time_in_past");

        if (TimeRange is { } kept && timeRange.EndUtc - timeRange.StartUtc != kept.EndUtc - kept.StartUtc)
            throw new InvalidOperationException("schedule.moved_class_length_changed");

        var was = TimeRange?.StartUtc ?? OriginalStart ?? nowUtc;
        TimeRange = timeRange;
        Status = ScheduleSlotStatus.BookingOpen;
        Touch(nowUtc);
        AddDomainEvent(new ScheduleUpdated(
            TenantId, Id, nowUtc, Title, timeRange.StartUtc, timeRange.EndUtc, ResolveLocation(location), Owner, Format,
            OriginalStart, EffectiveParts));
        AddDomainEvent(new ClassNewTimeChosen(TenantId, Id, nowUtc, was, timeRange.StartUtc, timeRange.EndUtc));
    }

    private void EnsureNotCancelled()
    {
        if (Status == ScheduleSlotStatus.Cancelled)
        {
            throw new InvalidOperationException("schedule.class_cancelled");
        }
    }

    private void AddDomainEvent(object domainEvent)
    {
        _domainEvents.Add(domainEvent);
    }
}
