using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

public sealed class ScheduleSlot : ITenantOwned
{
    private readonly List<object> _domainEvents = [];

    public ScheduleSlotId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public TimeRange TimeRange { get; private set; }
    public int Capacity { get; private set; }
    public ScheduleSlotStatus Status { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    // Required by EF Core for materialization.
    private ScheduleSlot() { }

    private ScheduleSlot(ScheduleSlotId id, TenantId tenantId, TimeRange timeRange, int capacity)
    {
        Id = id;
        TenantId = tenantId;
        TimeRange = timeRange;
        Capacity = capacity;
        Status = ScheduleSlotStatus.Draft;
    }

    public static ScheduleSlot Create(TenantId tenantId, TimeRange timeRange, int capacity)
    {
        if (!timeRange.IsValid())
        {
            throw new InvalidOperationException("schedule.slot_invalid_time_range");
        }

        if (capacity <= 0)
        {
            throw new InvalidOperationException("schedule.capacity_invalid");
        }

        var slot = new ScheduleSlot(ScheduleSlotId.New(), tenantId, timeRange, capacity);
        slot.AddDomainEvent(new ScheduleCreated(tenantId, slot.Id, DateTimeOffset.UtcNow, capacity));

        return slot;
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
