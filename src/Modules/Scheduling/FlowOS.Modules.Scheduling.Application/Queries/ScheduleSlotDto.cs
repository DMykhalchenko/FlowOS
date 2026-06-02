using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record ScheduleSlotDto(
    Guid Id,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string Status)
{
    public static ScheduleSlotDto From(ScheduleSlot slot) => new(
        slot.Id.Value,
        slot.TimeRange.StartUtc,
        slot.TimeRange.EndUtc,
        slot.Capacity,
        slot.Status.ToString());
}
