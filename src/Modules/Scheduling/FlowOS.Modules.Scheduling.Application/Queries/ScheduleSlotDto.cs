// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record ScheduleSlotDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string Status,
    string EventType = "Class")
{
    public static ScheduleSlotDto From(ScheduleSlot slot) => new(
        slot.Id.Value,
        slot.Title,
        slot.TimeRange.StartUtc,
        slot.TimeRange.EndUtc,
        slot.Capacity,
        slot.Status.ToString(),
        slot.EventType.ToString());
}
