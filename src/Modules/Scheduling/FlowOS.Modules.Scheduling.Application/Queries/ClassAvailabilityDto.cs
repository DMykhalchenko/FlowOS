// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record ClassAvailabilityDto(
    Guid SlotId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    int BookedCount,
    bool IsOpen,
    bool SlotStatusIsBookingOpen);
