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
    public string Title { get; private set; } = string.Empty;
    // #2507 — a series carried NO discipline at all, so every slot it materialised was untagged and
    // therefore invisible to every student once discovery began filtering by discipline (#2500). This
    // is why 73 of 76 open slots had none: the series path was structurally incapable of tagging them.
    public string Discipline { get; private set; } = string.Empty;
    // #2530 — the space every occurrence happens in. The series had none, so every recurring class was
    // placeless BY CONSTRUCTION — the same shape as the missing discipline (#2507), and the reason the
    // feed's location slot has never had anything to show. Nullable while a studio may have no hall yet.
    public HallId HallId { get; private set; }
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
        string title,
        string discipline,
        int capacity,
        StudioInstructorId? instructorId,
        DayOfWeek dayOfWeek,
        TimeSpan startTime,
        TimeSpan duration,
        HallId hallId)
    {
        Id = id;
        TenantId = tenantId;
        Title = title;
        Discipline = discipline;
        Capacity = capacity;
        InstructorId = instructorId;
        DayOfWeek = dayOfWeek;
        StartTime = startTime;
        Duration = duration;
        HallId = hallId;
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
        HallId hallId)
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

        return new RecurringSchedule(RecurringScheduleId.New(), tenantId, title.Trim(), discipline.Trim(), capacity, instructorId, dayOfWeek, startTime, duration, hallId);
    }

    // Materialises concrete ScheduleSlot instances for each DayOfWeek occurrence in [from, to].
    // All slots carry RecurrenceGroupId = Id.Value, linking them back to this template (DEC-034).
    public IReadOnlyList<ScheduleSlot> MaterialiseSlots(DateTimeOffset from, DateTimeOffset to)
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
                var startUtc = new DateTimeOffset(current + StartTime, TimeSpan.Zero);
                var endUtc = startUtc + Duration;
                slots.Add(ScheduleSlot.Create(TenantId, Title, new TimeRange(startUtc, endUtc), Capacity, Discipline, HallId, InstructorId, Id.Value));
            }

            current = current.AddDays(1);
        }

        if (slots.Count > 0)
            AddDomainEvent(new RecurringSlotsMaterialised(TenantId, Id, slots.Count, DateTimeOffset.UtcNow));

        return slots.AsReadOnly();
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
