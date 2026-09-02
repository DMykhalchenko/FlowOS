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
    string EventType = "Class",
    // #4952 — nullable: a venue-less slot has neither. Guid.Empty (the old `default`) was already a
    // stand-in for "none"; a real null replaces it rather than adding a second "no value" convention.
    Guid? TenantId = null,
    Guid? HallId = null,
    string? Description = null,
    DateTimeOffset UpdatedAt = default,
    int Sequence = 0)
{
    public static ScheduleSlotDto From(ScheduleSlot slot) => new(
        slot.Id.Value,
        slot.Title,
        slot.TimeRange.StartUtc,
        slot.TimeRange.EndUtc,
        slot.Capacity,
        slot.Status.ToString(),
        slot.EventType.ToString(),
        slot.TenantId?.Value,
        slot.HallId?.Value,
        slot.Description,
        slot.UpdatedAt,
        slot.Sequence);
}
