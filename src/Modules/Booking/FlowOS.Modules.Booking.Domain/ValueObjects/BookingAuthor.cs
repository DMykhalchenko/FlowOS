// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// #12829 — who made the booking: the person who takes the seat, or a host for them. BookingSource cannot say it: SelfService covers both.
// Persisted by ORDINAL: append-only, numbers written out. Unknown is 0, so every row written before the column existed reads as unknown.
public enum BookingAuthor
{
    Unknown = 0,
    Person = 1,

    /// <summary>A studio's staff, the class's owner or the person at the door made it for somebody else.</summary>
    Host = 2,
}
