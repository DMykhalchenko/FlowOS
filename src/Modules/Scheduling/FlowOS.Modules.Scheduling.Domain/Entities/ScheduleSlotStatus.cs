// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.Entities;

public enum ScheduleSlotStatus
{
    Draft = 0,
    BookingOpen = 1,
    Cancelled = 2,
    // #7309 / DEC-182 — a BookingOpen class the host stopped by hand; appended, the status is persisted by ordinal.
    Paused = 3,
    // #7347 / DEC-229 item 5 — a running class held by an alarm; a state of its own, not a pause. Appended, persisted by ordinal.
    Alarm = 4,
    // #7347 / DEC-385 item 6 — an alarm outlasted the space's threshold: the class is moved, its bookings and payment kept, and the host has yet to choose the new time.
    // Appended, persisted by ordinal.
    MovedPending = 5
}
