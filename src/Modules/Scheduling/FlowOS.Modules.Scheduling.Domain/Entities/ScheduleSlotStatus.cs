// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.Entities;

public enum ScheduleSlotStatus
{
    Draft = 0,
    BookingOpen = 1,
    Cancelled = 2,
    // #7309 / DEC-182 — a BookingOpen class the host stopped by hand; appended, the status is persisted by ordinal.
    Paused = 3
}
