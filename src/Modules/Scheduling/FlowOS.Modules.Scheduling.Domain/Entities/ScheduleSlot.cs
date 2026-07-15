using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

public sealed class ScheduleSlot : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public ScheduleSlotId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public TimeRange TimeRange { get; private set; }
    public int Capacity { get; private set; }
    public ScheduleSlotStatus Status { get; private set; }
    // DEC-031: tenant-local FK to the studio instructor roster; null = no instructor assigned.
    public StudioInstructorId? InstructorId { get; private set; }
    // DEC-034: links this slot to a RecurringSchedule materialisation group; null = standalone slot.
    public Guid? RecurrenceGroupId { get; private set; }
    // #2534 — the SPACE this class is held in. Required: a class nobody can find their way to is not a
    // class, and the feed's location slot had nothing to show for as long as this was optional (#2530).
    // Capacity ≤ hall.Capacity (INV-SCH-HALL-001).
    public HallId HallId { get; private set; }
    // Discipline taxonomy key (a plain slug carried from the Practitioner taxonomy by the Web host);
    // null = no discipline. Scheduling stores only the string — it never references Practitioner types.
    public string? Discipline { get; private set; }
    // Studio drop-in price for this class, in raw kopecks (the platform's Money storage convention);
    // null = no price set, 0 = free class. Money is used only at the Web boundary for UAH conversion.
    public long? PriceKopecks { get; private set; }
    // A longer class blurb (#2247); null = no description. Distinct from Title (short label).
    public string? Description { get; private set; }
    // #2095 — the class cover image, a media URL returned by FlowOS.Media.MediaUploadService (same
    // upload-then-store-URL shape as Hall.PhotoUrl); null = no image, rendered as the hero's empty state.
    public string? CoverImageUrl { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private ScheduleSlot() { }

    private ScheduleSlot(
        ScheduleSlotId id,
        TenantId tenantId,
        string title,
        TimeRange timeRange,
        int capacity,
        StudioInstructorId? instructorId,
        Guid? recurrenceGroupId,
        HallId hallId,
        string? discipline,
        long? priceKopecks,
        string? description,
        string? coverImageUrl)
    {
        Id = id;
        TenantId = tenantId;
        Title = title;
        TimeRange = timeRange;
        Capacity = capacity;
        Status = ScheduleSlotStatus.Draft;
        InstructorId = instructorId;
        RecurrenceGroupId = recurrenceGroupId;
        HallId = hallId;
        Discipline = discipline;
        PriceKopecks = priceKopecks;
        Description = description;
        CoverImageUrl = coverImageUrl;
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
    public static ScheduleSlot Create(
        TenantId tenantId,
        string title,
        TimeRange timeRange,
        int capacity,
        string discipline,
        HallId hallId,
        StudioInstructorId? instructorId = null,
        Guid? recurrenceGroupId = null,
        int? hallCapacity = null,
        long? priceKopecks = null,
        string? description = null,
        string? coverImageUrl = null)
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

        if (hallCapacity.HasValue && capacity > hallCapacity.Value)
            throw new InvalidOperationException("schedule.slot_capacity_exceeds_hall");

        if (priceKopecks < 0)
            throw new InvalidOperationException("schedule.price_negative");

        var normalizedDiscipline = discipline.Trim();
        var normalizedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

        if (normalizedDescription is { Length: > 2000 })
            throw new InvalidOperationException("schedule.slot_description_too_long");

        var normalizedCoverImageUrl = string.IsNullOrWhiteSpace(coverImageUrl) ? null : coverImageUrl.Trim();

        var slot = new ScheduleSlot(ScheduleSlotId.New(), tenantId, title.Trim(), timeRange, capacity, instructorId, recurrenceGroupId, hallId, normalizedDiscipline, priceKopecks, normalizedDescription, normalizedCoverImageUrl);
        slot.AddDomainEvent(new ScheduleCreated(tenantId, slot.Id, DateTimeOffset.UtcNow, capacity, title));

        if (instructorId.HasValue)
            slot.AddDomainEvent(new SlotInstructorAssigned(tenantId, slot.Id, instructorId.Value, DateTimeOffset.UtcNow));

        return slot;
    }

    // DEC-031: substitution — changes the instructor on an existing slot.
    public void AssignInstructor(StudioInstructorId instructorId)
    {
        EnsureNotCancelled();
        InstructorId = instructorId;
        AddDomainEvent(new SlotInstructorAssigned(TenantId, Id, instructorId, DateTimeOffset.UtcNow));
    }

    // #2805 — a slot is bookable only while it is open AND has not yet begun. ScheduleSlotStatus has no
    // terminal state, so a past class stays BookingOpen forever; without the time half, the public booking
    // path accepted a booking for a class that had already started. This is the one place the rule lives —
    // every booking entry point asks it rather than re-checking Status alone.
    public bool IsBookableAt(DateTimeOffset now) =>
        Status == ScheduleSlotStatus.BookingOpen && TimeRange.StartUtc > now;

    // #1904: self-service claim by a practitioner — narrower than AssignInstructor (admin substitution):
    // only from BookingOpen, only when unassigned. Distinct event keeps "studio moved someone in" vs
    // "practitioner claimed it themselves" separately auditable.
    public void ClaimByPractitioner(StudioInstructorId instructorId)
    {
        EnsureNotCancelled();

        if (Status != ScheduleSlotStatus.BookingOpen)
            throw new InvalidOperationException("schedule.slot_not_open_for_claim");

        if (InstructorId.HasValue)
            throw new InvalidOperationException("schedule.slot_already_claimed");

        InstructorId = instructorId;
        AddDomainEvent(new SlotClaimedByPractitioner(TenantId, Id, instructorId, DateTimeOffset.UtcNow));
    }

    public void UpdateTimeRange(TimeRange timeRange)
    {
        if (!timeRange.IsValid())
        {
            throw new InvalidOperationException("schedule.slot_invalid_time_range");
        }

        EnsureNotCancelled();
        TimeRange = timeRange;
    }

    // Edit an existing slot's descriptive fields (#2173). Re-runs the same invariants Create enforces —
    // the hall-capacity invariant (INV-SCH-HALL-001) whenever a hall is set, and the non-negative price
    // rule — so editing can never move a slot into a state the create path would have rejected. The
    // caller passes the current hall's capacity (loaded like the create handler); null hallCapacity
    // skips the hall check (no hall, or capacity unknown). Time is edited separately via UpdateTimeRange.
    public void UpdateDetails(
        string title,
        string discipline,
        HallId hallId,
        int capacity,
        long? priceKopecks,
        int? hallCapacity,
        string? description = null)
    {
        EnsureNotCancelled();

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
    }

    // #2095 — sets the class cover image (a media URL from FlowOS.Media.MediaUploadService), independent
    // of UpdateDetails: the create/edit form uploads the file first, then carries only the resulting URL
    // here — the same upload-then-store-URL shape as Hall.PhotoUrl. Null/whitespace clears the image
    // (empty state), matching how a blank Опис clears the description.
    public void SetCoverImage(string? coverImageUrl)
    {
        EnsureNotCancelled();
        CoverImageUrl = string.IsNullOrWhiteSpace(coverImageUrl) ? null : coverImageUrl.Trim();
    }

    public void OpenBooking()
    {
        EnsureNotCancelled();
        Status = ScheduleSlotStatus.BookingOpen;
        AddDomainEvent(new BookingOpened(TenantId, Id, DateTimeOffset.UtcNow, Capacity));
    }

    public void Cancel(string reasonCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        Status = ScheduleSlotStatus.Cancelled;
        AddDomainEvent(new ClassCancelled(TenantId, Id, DateTimeOffset.UtcNow, reasonCode));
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
