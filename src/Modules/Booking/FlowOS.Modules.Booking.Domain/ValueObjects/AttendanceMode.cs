// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// #7370 / DEC-233 items 4–5 — how the person attends a class: in the hall, or through the online room. A booking
// carries it so a hybrid class can count hall seats apart from the online part (which is not limited).
//
// Persisted by ORDINAL (BookingDbContext) and serialised by ordinal in the outbox, so the numbers are written out
// and a new value goes at the END, never in reading order (see OccurrenceStatus, #3087).
public enum AttendanceMode
{
    InPerson = 0,
    Online = 1,
}
