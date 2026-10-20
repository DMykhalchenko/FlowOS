// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Online;

// #6978 — where a class is held: in a place, or in an external video room. Orthogonal to
// ScheduleEventType (an Individual or Series class can be online), so it is its own axis rather than
// a fourth event type. Fixed at creation (INV-SCH-011).
//
// Persisted to the DATABASE as a string (SchedulingDbContext), but the OUTBOX serialises this enum by
// ORDINAL — ScheduleCreated.Format goes on the wire as a number (see SlotOwnerKind for the measured
// trap). So the numbers are written out and a new value goes at the END, never in reading order.
public enum ClassFormat
{
    InPerson = 0,
    Online = 1,
    // #7308 / DEC-196 — a hall (or address) AND a room link; the online part is not limited. Appended: the outbox writes the ordinal.
    Hybrid = 2,
}
