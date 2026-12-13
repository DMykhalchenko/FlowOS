// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// The hall at minute precision (D47-P3, #10828 layer 3d-2): GetHallOccupancyQuery answers per whole hour, which cannot strike out 19:00–19:15 for a class that starts at 19:30.
// Days are local days of TimeZoneId, from FromDate; at most GetHallBusyIntervalsHandler.MaxDays, a whole month (#7661). No clock is read: what is already past is the caller's to grey out.
// ExcludeSlotId is the class being edited: its own stretch must not strike out its own time (the same parameter SlotAvailabilityGuard passes when a class is moved).
public sealed record GetHallBusyIntervalsQuery(
    TenantId TenantId,
    HallId HallId,
    DateOnly FromDate,
    int Days,
    string TimeZoneId,
    Guid? ExcludeSlotId = null);
