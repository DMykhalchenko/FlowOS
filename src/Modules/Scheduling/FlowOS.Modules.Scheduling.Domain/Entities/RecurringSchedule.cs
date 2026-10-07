// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

// DEC-034: a template that materialises discrete ScheduleSlot instances linked by RecurrenceGroupId.
// No RRULE exception engine; each occurrence is an ordinary slot — individually bookable and cancellable.
public sealed class RecurringSchedule : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public RecurringScheduleId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    // DEC-094 rule 1 (#4543) — the owner every occurrence this template materialises inherits. It is
    // here for the reason #2507 (discipline) and #2530 (hall) are: this aggregate mints slots, so any
    // field ScheduleSlot requires and this one lacks makes every recurring class structurally defective
    // — twice now, both found by a build error after the design was already settled. Ownership is the
    // third instance of that same shape, so it is added in the same change as the slot's, not after it.
    public SlotOwner Owner { get; private set; }
    public string Title { get; private set; } = string.Empty;
    // #2507 — a series carried NO discipline at all, so every slot it materialised was untagged and
    // therefore invisible to every student once discovery began filtering by discipline (#2500). This
    // is why 73 of 76 open slots had none: the series path was structurally incapable of tagging them.
    public string Discipline { get; private set; } = string.Empty;
    // #2530 — the space every occurrence happens in. The series had none, so every recurring class was
    // placeless BY CONSTRUCTION — the same shape as the missing discipline (#2507), and the reason the
    // feed's location slot has never had anything to show. Nullable while a studio may have no hall yet.
    // #6978 / DEC-163 slice 5b — null for an online template: the room link is the venue (INV-SCH-010), so
    // there is no hall. Every in-person template still has one.
    public HallId? HallId { get; private set; }
    // #6978 — fixed at creation like the slot's (INV-SCH-011); every occurrence materialised inherits both.
    // The link never travels in RecurringSlotsMaterialised or any other event (DEC-163 rule 4).
    public ClassFormat Format { get; private set; }
    public MeetingLink? MeetingLink { get; private set; }
    public int Capacity { get; private set; }
    public StudioInstructorId? InstructorId { get; private set; }
    public DayOfWeek DayOfWeek { get; private set; }
    // UTC time-of-day for each occurrence — no per-occurrence timezone machinery (DEC-034).
    public TimeSpan StartTime { get; private set; }
    public TimeSpan Duration { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    private RecurringSchedule() { }

    private RecurringSchedule(
        RecurringScheduleId id,
        TenantId tenantId,
        SlotOwner owner,
        string title,
        string discipline,
        int capacity,
        StudioInstructorId? instructorId,
        DayOfWeek dayOfWeek,
        TimeSpan startTime,
        TimeSpan duration,
        HallId? hallId,
        ClassFormat format,
        MeetingLink? meetingLink)
    {
        Id = id;
        TenantId = tenantId;
        Owner = owner;
        Title = title;
        Discipline = discipline;
        Capacity = capacity;
        InstructorId = instructorId;
        DayOfWeek = dayOfWeek;
        StartTime = startTime;
        Duration = duration;
        HallId = hallId;
        Format = format;
        MeetingLink = meetingLink;
    }

    public static RecurringSchedule Create(
        TenantId tenantId,
        string title,
        string discipline,
        int capacity,
        StudioInstructorId? instructorId,
        DayOfWeek dayOfWeek,
        TimeSpan startTime,
        TimeSpan duration,
        HallId? hallId,
        // DEC-094 rule 1 (#4543) — mirrors ScheduleSlot.Create's parameter exactly, default included:
        // null means the studio owns the series, which is true of every series that exists today.
        SlotOwner? ownedBy = null,
        // #6978 — the Pro gate is the Application handler's, not ours (as on ScheduleSlot.Create).
        ClassFormat format = ClassFormat.InPerson,
        string? meetingLink = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new InvalidOperationException("scheduling.recurring_title_required");

        if (string.IsNullOrWhiteSpace(discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (title.Length > 120)
            throw new InvalidOperationException("scheduling.recurring_title_too_long");

        if (capacity <= 0)
            throw new InvalidOperationException("schedule.capacity_invalid");

        if (duration <= TimeSpan.Zero)
            throw new InvalidOperationException("scheduling.recurring_duration_invalid");

        var link = ResolveMeetingLink(format, meetingLink, hallId);

        var resolvedOwner = ownedBy ?? SlotOwner.Studio(tenantId);

        if (resolvedOwner.IsUnowned)
            throw new InvalidOperationException("scheduling.recurring_owner_required");

        if (!resolvedOwner.IsCoherentWith(tenantId))
            throw new InvalidOperationException("scheduling.recurring_owner_tenant_mismatch");

        return new RecurringSchedule(RecurringScheduleId.New(), tenantId, resolvedOwner, title.Trim(), discipline.Trim(), capacity, instructorId, dayOfWeek, startTime, duration, hallId, format, link);
    }

    // INV-SCH-008/009/010 for a template: an online one needs a link and no hall; an in-person one needs a
    // hall (the column was NOT NULL before online existed) and no link. The occurrence re-checks the same
    // shape in ScheduleSlot, so this only fails EARLIER, at the template, instead of at materialisation.
    private static MeetingLink? ResolveMeetingLink(ClassFormat format, string? meetingLink, HallId? hallId)
    {
        if (format == ClassFormat.InPerson)
        {
            if (!string.IsNullOrWhiteSpace(meetingLink))
                throw new InvalidOperationException("schedule.meeting_link_requires_online");

            if (hallId is null)
                throw new InvalidOperationException("scheduling.recurring_hall_required");

            return null;
        }

        if (string.IsNullOrWhiteSpace(meetingLink))
            throw new InvalidOperationException("schedule.online_link_required");

        if (hallId is not null)
            throw new InvalidOperationException("schedule.online_class_has_no_venue");

        return FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(meetingLink);
    }

    // Materialises concrete ScheduleSlot instances for each DayOfWeek occurrence in [from, to].
    // All slots carry RecurrenceGroupId = Id.Value, linking them back to this template (DEC-034).
    //
    // #3058 — `zone` is required, and the required-ness is the point. This aggregate holds a WALL CLOCK
    // (DayOfWeek + StartTime + Duration) while its sibling ScheduleSlot holds a TimeRange of true
    // instants: the two disagree about what a time IS, which is where the ambiguity lived. Until the zone
    // is named, "Saturdays at 17:00" does not identify a moment, and the old signature let a caller skip
    // saying so — it then assumed UTC, silently, for every occurrence of every series.
    public IReadOnlyList<ScheduleSlot> MaterialiseSlots(DateTimeOffset from, DateTimeOffset to, TimeZoneInfo zone)
    {
        if (to <= from)
            throw new InvalidOperationException("scheduling.recurring_materialise_invalid_range");

        var slots = new List<ScheduleSlot>();
        var current = from.UtcDateTime.Date;
        var end = to.UtcDateTime.Date;

        while (current <= end)
        {
            if (current.DayOfWeek == DayOfWeek)
            {
                // #3058 — `StartTime` is a WALL CLOCK ("Saturdays at 17:00"), and a wall clock means
                // nothing without a zone. This used to be `new DateTimeOffset(current + StartTime,
                // TimeSpan.Zero)`, which did not convert it but RELABELLED it as UTC — so every occurrence
                // of every recurring schedule landed three hours off in summer Kyiv, silently, without an
                // admin ever touching the create form.
                //
                // The zone is a PARAMETER, never read from config here: the domain has no infrastructure
                // dependencies, and passing it makes the ambiguity impossible to ignore — you cannot
                // materialise a schedule without saying what "17:00" means. The offset is resolved per
                // occurrence, not once, because a series spanning a DST change needs a different offset
                // on either side of it.
                // `current` descends from `from.UtcDateTime.Date`, so it carries Kind=Utc — and a
                // DateTimeOffset refuses any non-zero offset on a Utc-kind DateTime. The Kind has to be
                // dropped explicitly, because this value is neither UTC nor local: it is a wall clock,
                // which is exactly the distinction the old code collapsed.
                var wallClock = DateTime.SpecifyKind(current + StartTime, DateTimeKind.Unspecified);
                var startUtc = new DateTimeOffset(wallClock, zone.GetUtcOffset(wallClock)).ToUniversalTime();
                var endUtc = startUtc + Duration;
                // #3351 — CreateHistoricalFixture, not Create: [from, to] is caller-supplied and can
                // legitimately include a day whose wall-clock time has already passed (backfilling a
                // window that started earlier, or materialising later in the day than the template's own
                // time on today's occurrence). Neither is a live user picking a past date on the create
                // form — the guard that refuses that lives on CreateScheduleSlotCommand/
                // CreateSlotSeriesCommand instead.
                // #3330 — every occurrence this materialises shares Id.Value as its RecurrenceGroupId, so
                // it is always Series; ScheduleSlot's own guard would refuse any other EventType paired
                // with a recurrence group.
                // #4543 — the occurrence inherits the SERIES's owner, not its tenant's identity: a practitioner
                // running a weekly class in a rented hall owns every week of it, and re-deriving the owner
                // from TenantId here would silently hand each occurrence back to the venue.
                slots.Add(ScheduleSlot.CreateHistoricalFixture(TenantId, Title, new TimeRange(startUtc, endUtc), Capacity, Discipline, HallId, InstructorId, Id.Value, eventType: ScheduleEventType.Series, ownedBy: Owner, format: Format, meetingLink: MeetingLink?.Value));
            }

            current = current.AddDays(1);
        }

        if (slots.Count > 0)
            AddDomainEvent(new RecurringSlotsMaterialised(TenantId, Id, slots.Count, DateTimeOffset.UtcNow, Owner));

        return slots.AsReadOnly();
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
