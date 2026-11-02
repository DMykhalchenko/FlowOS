// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// #7328 / DEC-211 — how the booking came to exist. A fact the aggregate states, not a switch for one consumer: what each
// listener does with it (Notifications sends no «you are booked» for a walk-in) is decided by that listener.
// Persisted by ORDINAL: append-only, numbers written out. SelfService is 0 because every row written before this column
// existed was made by the person or by a host booking ahead of the class.
public enum BookingSource
{
    SelfService = 0,

    /// <summary>The conductor admitted a person who came without a booking, on a class that may be under way.</summary>
    WalkIn = 1,

    /// <summary>DEC-394 — the teacher invited the student to the teacher's own class and the student accepted. Appended: the source is persisted by ordinal.</summary>
    TeacherInvitation = 2,
}
